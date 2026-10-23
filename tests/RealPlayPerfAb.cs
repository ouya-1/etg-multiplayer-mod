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
using UnityEngine;

// #304 P2 A/B + OFF/ON equivalence probe fixture (client B only; it never replaces product state).
//
// A/B (ETGM_PERF_AB=1, ETGM_PERF_ITEM=P2): after the session/GameManager are ready and 10 s have
// elapsed, six 30 s segments alternate A=OFF (patch removed) and B=ON (patch installed). The pair
// is toggled only at a segment boundary through EtgMultiplayerPlugin.SetPerfP2Patched (cold
// boundary, never inside the per-frame path) and the fixture writes
// <probe output>/perf-ab-segments.tsv, i.e. <nativeRun>/B/perf-ab-segments.tsv on the client.
// A failed install/toggle is not hidden: patchOk=0 is written for that segment and the status
// file reports UNCOVERED/blocked; no row is fabricated.
//
// Equivalence (ETGM_PERF_P2_EQUIV=1): the fixture toggles the real product patch OFF/ON in 1.5 s
// windows (pair k = OFF window then ON window), lets the product's own scan run in each window,
// then snapshots the product's FINAL localPlayerMeshes/localPlayerTrails state through
// reflection: projectile id, sprite id, collection id, child path, renderer.enabled,
// activeInHierarchy and MeshFilter.sharedMesh.vertexCount. The OFF and ON snapshots of one pair
// are compared per item; every row lands in <probe output>/p2-sprite-equivalence.tsv with
// projectileId/spriteKind/childPath/collectionId/equal first, plus window/mode/frame and the
// final gating columns so a reviewer can re-check the single row. 0 rows with equal=0 and the
// same pair set means the patched 0.10 s scan discovers exactly what the legacy 0.05 s scan does.
public sealed partial class RealPlayProbe
{
    private static readonly bool perfAbEnabled = Environment.GetEnvironmentVariable("ETGM_PERF_AB") == "1";
    private static readonly bool perfAbEquivEnabled = Environment.GetEnvironmentVariable("ETGM_PERF_P2_EQUIV") == "1";
    private const float PerfAbReadySeconds = 10f;
    private const float PerfAbSegmentSeconds = 30f;
    private const int PerfAbSegments = 6;

    private const float PerfEqReadySeconds = 5f;
    private const float PerfEqWindowSeconds = 1.5f;
    private const int PerfEqPairs = 4;
    private const int PerfEqMinScansPerWindow = 2;

    private sealed class PerfAbRow
    {
        public int projectileId, spriteId, collectionId, filterId, frame, meshVertexCount;
        public string spriteKind, childPath;
        public bool rendererEnabled, active, windowOn;
    }

    private bool paInstalled, paFinished;
    private StreamWriter paSegments;
    private int paSegment, paFrames;
    private float paReadySince = -1f, paSegmentStart;
    private bool paOn, paPatchOk = true, paPatchBlocked;
    private string paPatchBlockedReason = "", paLastProductReceipt = "";
    private bool paProductReceiptMissing;
    private string paItem = "P2";
    private readonly List<int> paBulletCounts = new List<int>();
    private int paSegmentsWritten, paPatchFailures;

    private bool pxInstalled;
    private StreamWriter pxRows;
    private int pxWindowIndex, pxPairsDone, pxRowsWritten, pxDiffRows, pxEmptyPairs, pxScanMissingWindows;
    private float pxReadySince = -1f, pxWindowStart;
    private bool pxWindowOn, pxBlocked;
    private string pxBlockedReason;
    private Dictionary<string, PerfAbRow> pxPrevious;
    private int pxPreviousFrame;
    private bool pxPreviousOn;
    private long pxScansAtWindowStart = -1;
    private bool pxSnapshotFailed;
    private string pxSnapshotFailure = "";
    private string pxReflectionBlockedReason = "";
    private string pxReflectionOp = "";

    private MethodInfo paSetPatchedMethod, paReceiptMethod;
    private FieldInfo paLocalMeshesField, paLocalTrailsField;

    private void PerfAbInstall()
    {
        if (!perfAbEnabled && !perfAbEquivEnabled) return;
        if (paInstalled || pxInstalled) return;
        try
        {
            paItem = Environment.GetEnvironmentVariable("ETGM_PERF_ITEM");
            if (string.IsNullOrEmpty(paItem)) paItem = "P2";
            paSetPatchedMethod = AccessTools.Method(typeof(EtgMultiplayerPlugin), "SetPerfP2Patched",
                new Type[] { typeof(bool) });
            paReceiptMethod = AccessTools.Method(typeof(EtgMultiplayerPlugin), "PerfP2Receipt");
            if (perfAbEnabled && !perfAbEquivEnabled)
            {
                paSegments = new StreamWriter(Path.Combine(output, "perf-ab-segments.tsv"), false, Encoding.UTF8);
                paSegments.WriteLine("segment" + "\t" + "mode" + "\t" + "startSeconds" + "\t"
                    + "endSeconds" + "\t" + "activeSeconds" + "\t" + "frames" + "\t"
                    + "bulletsMedian" + "\t" + "bulletsMax" + "\t" + "patchOk" + "\t" + "perfItem");
                paSegments.Flush();
                paInstalled = true;
                Log("PERF-AB installed item=" + paItem + " segmentSeconds="
                    + PerfAbSegmentSeconds.ToString("F0", CultureInfo.InvariantCulture));
            }
            if (perfAbEquivEnabled)
            {
                FieldInfo requested = AccessTools.Field(typeof(EtgMultiplayerPlugin), "PerfP2Requested");
                if (requested == null || !(bool)requested.GetValue(null))
                {
                    pxBlocked = true;
                    pxBlockedReason = "BLOCKED(equiv-requires-ETGM_PERF_P2)";
                    Log("PERF-EQUIV " + pxBlockedReason);
                    WritePerfAbEquivBlockedEvidence(pxBlockedReason);
                    WritePerfAbReceipt(pxBlockedReason);
                    WritePerfAbStatus(pxBlockedReason);
                    return;
                }
                paLocalMeshesField = AccessTools.Field(typeof(EtgMultiplayerPlugin), "localPlayerMeshes");
                paLocalTrailsField = AccessTools.Field(typeof(EtgMultiplayerPlugin), "localPlayerTrails");
                pxRows = new StreamWriter(Path.Combine(output, "p2-sprite-equivalence.tsv"), false, Encoding.UTF8);
                pxRows.WriteLine(PerfEqTsvHeader());
                pxRows.Flush();
                pxInstalled = true;
                Log("PERF-EQUIV installed item=" + paItem + " windowSeconds="
                    + PerfEqWindowSeconds.ToString("F2", CultureInfo.InvariantCulture)
                    + " pairs=" + PerfEqPairs.ToString(CultureInfo.InvariantCulture));
            }
            WritePerfAbStatus("installed");
            WritePerfAbReceipt("installed");
        }
        catch (Exception e)
        {
            paInstalled = false;
            pxInstalled = false;
            PerfAbCloseWriters();
            Log("PERF-AB install-failure " + e);
        }
    }

    private void PerfAbTick(int frame, float now)
    {
        if (paFinished) return;
        try
        {
            if (pxInstalled) PerfEquivTick(now);
            if (!paInstalled) return;
            if (mod == null || !GameManager.HasInstance || GameManager.Instance.IsLoadingLevel)
            {
                paReadySince = -1f;
                return;
            }
            if (!PerfAbTargetRole()) return;
            if (!Field<bool>("sessionStarted")) { paReadySince = -1f; return; }
            if (paReadySince < 0f) paReadySince = now;
            if (now - paReadySince < PerfAbReadySeconds) return;
            if (paSegmentStart <= 0f) PerfAbStartSegment(now);
            paFrames++;
            int bullets = 0;
            try { bullets = StaticReferenceManager.AllProjectiles.Count; } catch (Exception) { }
            paBulletCounts.Add(bullets);
            if (now - paSegmentStart >= PerfAbSegmentSeconds) PerfAbEndSegment(now);
        }
        catch (Exception e)
        {
            Log("PERF-AB tick-failure " + e.GetType().Name + ": " + e.Message);
            if (pxInstalled || perfAbEquivEnabled)
            {
                // B1: a scan/reflection exception is not swallowed into "no data".
                pxBlocked = true;
                pxBlockedReason = "BLOCKED(equiv-tick-failure:" + e.GetType().Name + ")";
                pxSnapshotFailure = e.GetType().Name + ": " + e.Message;
                WritePerfAbEquivBlockedEvidence(pxBlockedReason);
            }
            WritePerfAbStatus(pxBlockedReason ?? "tick-failure");
            PerfAbFinish();
        }
    }

    private void PerfEquivTick(float now)
    {
        if (pxBlocked) return;
        if (mod == null || !GameManager.HasInstance || GameManager.Instance.IsLoadingLevel)
        {
            pxReadySince = -1f;
            return;
        }
        if (!PerfAbTargetRole()) return;
        if (!Field<bool>("sessionStarted")) { pxReadySince = -1f; return; }
        if (pxReadySince < 0f) pxReadySince = now;
        if (now - pxReadySince < PerfEqReadySeconds) return;
        if (pxWindowStart <= 0f)
        {
            // Pair k always starts with the OFF window and is followed by the ON window, so the
            // comparison direction is fixed for every pair (never reversed by the previous pair).
            pxWindowOn = !PerfEqRules.OffWindow(pxWindowIndex);
            if (!PerfAbApplyPatch(pxWindowOn))
            {
                pxBlocked = true;
                pxBlockedReason = "UNCOVERED(p2-install-failed)";
                WritePerfAbStatus(pxBlockedReason);
                PerfAbFinish();
                return;
            }
            pxWindowStart = now;
            pxScansAtWindowStart = PerfAbScanCount();
            Log("PERF-EQUIV window=" + pxWindowIndex + " mode=off start=" + now.ToString("F3", CultureInfo.InvariantCulture));
            return;
        }
        if (now - pxWindowStart < PerfEqWindowSeconds) return;
        long scansNow = PerfAbScanCount();
        long scanDelta = pxScansAtWindowStart < 0 || scansNow < 0 ? -1 : scansNow - pxScansAtWindowStart;
        Dictionary<string, PerfAbRow> snapshot = PerfEquivSnapshot(Time.frameCount);
        if (!string.IsNullOrEmpty(pxReflectionBlockedReason))
        {
            // B1-a: even when this window's snapshot succeeded, an earlier reflection failure
            // stays blocked; it must reach the blocked summary/status, not a diff row.
            pxBlocked = true;
            pxBlockedReason = pxReflectionBlockedReason;
            Log("PERF-EQUIV " + pxBlockedReason + " window=" + pxWindowIndex
                + " snapshotFailure=" + pxSnapshotFailure);
            WritePerfAbEquivBlockedEvidence(pxBlockedReason);
            PerfAbFinish();
            return;
        }
        if (PerfEqRules.PairCloses(pxWindowIndex))
        {
            // Only the ON window closes a pair; the product receipt must show real scans in this
            // window before its localPlayerMeshes snapshot can be used as evidence.
            if (scanDelta < PerfEqMinScansPerWindow)
            {
                pxScanMissingWindows++;
                pxBlocked = true;
                pxBlockedReason = "BLOCKED(p2-scan-not-observed)";
                Log("PERF-EQUIV " + pxBlockedReason + " window=" + pxWindowIndex + " scanDelta=" + scanDelta.ToString(CultureInfo.InvariantCulture));
                WritePerfAbStatus(pxBlockedReason);
                PerfAbFinish();
                return;
            }
            if (pxPrevious == null || pxPreviousOn)
            {
                pxBlocked = true;
                pxBlockedReason = "BLOCKED(p2-window-pair-mismatch)";
                WritePerfAbStatus(pxBlockedReason);
                PerfAbFinish();
                return;
            }
            // An empty reflection table is not "equivalent"; it means the product scan found
            // nothing (menu/lobby or no local shots), so the pair cannot certify anything.
            string pairBlocked = PerfEqRules.PairBlockedReason(pxReflectionBlockedReason,
                pxPrevious.Count, snapshot.Count, null);
            if (pairBlocked != null)
            {
                if (pairBlocked == "BLOCKED(empty-snapshot)") pxEmptyPairs++;
                pxBlocked = true;
                pxBlockedReason = pairBlocked;
                Log("PERF-EQUIV " + pxBlockedReason + " offRows=" + pxPrevious.Count
                    + " onRows=" + snapshot.Count + " snapshotFailure=" + pxSnapshotFailure);
                WritePerfAbEquivBlockedEvidence(pxBlockedReason);
                PerfAbFinish();
                return;
            }
            PerfEquivWritePair(pxPrevious, snapshot, pxPreviousFrame, Time.frameCount);
            pxPairsDone++;
            pxPrevious = null;
            pxPreviousOn = false;
        }
        else
        {
            pxPrevious = snapshot;
            pxPreviousFrame = Time.frameCount;
            pxPreviousOn = false;
        }
        pxWindowIndex++;
        if (pxWindowIndex >= PerfEqPairs * 2)
        {
            Log("PERF-EQUIV finished windows=" + pxWindowIndex + " pairs=" + pxPairsDone
                + " rows=" + pxRowsWritten + " diffRows=" + pxDiffRows + " emptyPairs=" + pxEmptyPairs);
            WritePerfAbEquivSummary();
            PerfAbFinish();
            return;
        }
        pxWindowOn = !PerfEqRules.OffWindow(pxWindowIndex);
        if (!PerfAbApplyPatch(pxWindowOn))
        {
            pxBlocked = true;
            pxBlockedReason = "UNCOVERED(p2-install-failed)";
            WritePerfAbStatus(pxBlockedReason);
            PerfAbFinish();
            return;
        }
        pxWindowStart = now;
        pxScansAtWindowStart = PerfAbScanCount();
        Log("PERF-EQUIV window=" + pxWindowIndex + " mode=" + (pxWindowOn ? "on" : "off")
            + " start=" + now.ToString("F3", CultureInfo.InvariantCulture));
    }

    // Reads the product's FINAL capture state (not a re-enumeration): localPlayerMeshes has
    // already passed CaptureLocalPlayerMesh's activeInHierarchy/Collection/renderer/MeshFilter/
    // quad checks, so the snapshot is the discovered mesh set itself.
    // B1: a reflection failure is NEVER swallowed into an empty table. The exception type and its
    // original message are kept (pxSnapshotFailure) and the pair is blocked with
    // BLOCKED(reflection-unavailable:<reflected-member>); both go into the evidence JSON/ receipt.
    private Dictionary<string, PerfAbRow> PerfEquivSnapshot(int frame)
    {
        Dictionary<string, PerfAbRow> rows = new Dictionary<string, PerfAbRow>();
        // B1-a: pxSnapshotFailed/pxSnapshotFailure/pxReflectionBlockedReason are STICKY for the
        // whole run; a later successful snapshot must never clear an earlier reflection failure
        // (e.g. OFF window fails, ON window succeeds -> still BLOCKED, never a plain diff row).
        pxReflectionOp = "localPlayerMeshes";
        try
        {
            if (paLocalMeshesField == null)
            {
                pxSnapshotFailed = true;
                pxSnapshotFailure = PerfEqRules.StickyReflectionReason(pxSnapshotFailure,
                    "MissingField: localPlayerMeshes");
                pxReflectionBlockedReason = PerfEqRules.StickyReflectionReason(pxReflectionBlockedReason,
                    "BLOCKED(reflection-unavailable:localPlayerMeshes)");
                Log("PERF-EQUIV " + pxReflectionBlockedReason + " " + pxSnapshotFailure);
                return rows;
            }
            IDictionary meshes = paLocalMeshesField.GetValue(mod) as IDictionary;
            if (meshes != null)
            {
                foreach (DictionaryEntry entry in meshes)
                {
                    object local = entry.Value;
                    if (local == null) continue;
                    Type type = local.GetType();
                    pxReflectionOp = "LocalPlayerMesh.projectile";
                    Projectile projectile = type.GetField("projectile").GetValue(local) as Projectile;
                    pxReflectionOp = "LocalPlayerMesh.sprite";
                    tk2dBaseSprite sprite = type.GetField("sprite").GetValue(local) as tk2dBaseSprite;
                    if (sprite == null) continue;
                    MeshFilter filter = entry.Key as MeshFilter;
                    PerfAbRow row = PerfEquivRow(frame, projectile, sprite, "child", filter);
                    if (row == null) continue;
                    rows["m:" + row.projectileId.ToString(CultureInfo.InvariantCulture) + ":"
                        + row.filterId.ToString(CultureInfo.InvariantCulture) + ":"
                        + row.spriteId.ToString(CultureInfo.InvariantCulture)] = row;
                }
            }
            pxReflectionOp = "localPlayerTrails";
            if (paLocalTrailsField != null)
            {
                IDictionary trails = paLocalTrailsField.GetValue(mod) as IDictionary;
                if (trails != null)
                {
                    foreach (DictionaryEntry entry in trails)
                    {
                        TrailController controller = entry.Key as TrailController;
                        object source = entry.Value;
                        if (controller == null || source == null) continue;
                        Type type = source.GetType();
                        pxReflectionOp = "PlayerTrailSource.projectile";
                        Projectile projectile = type.GetField("projectile").GetValue(source) as Projectile;
                        pxReflectionOp = "PlayerTrailSource.trailSprite";
                        tk2dBaseSprite memo = type.GetField("trailSprite").GetValue(source) as tk2dBaseSprite;
                        tk2dBaseSprite sprite = memo;
                        if (sprite == null) sprite = controller.GetComponent<tk2dBaseSprite>();
                        if (sprite == null) continue;
                        PerfAbRow row = PerfEquivRow(frame, projectile, sprite, "trail", sprite.GetComponent<MeshFilter>());
                        if (row == null) continue;
                        rows["t:" + controller.GetInstanceID().ToString(CultureInfo.InvariantCulture) + ":"
                            + row.spriteId.ToString(CultureInfo.InvariantCulture)] = row;
                    }
                }
            }
        }
        catch (Exception e)
        {
            pxSnapshotFailed = true;
            pxSnapshotFailure = PerfEqRules.StickyReflectionReason(pxSnapshotFailure,
                e.GetType().Name + ": " + e.Message);
            pxReflectionBlockedReason = PerfEqRules.StickyReflectionReason(pxReflectionBlockedReason,
                "BLOCKED(reflection-unavailable:" + pxReflectionOp + ")");
            Log("PERF-EQUIV " + pxReflectionBlockedReason + " " + pxSnapshotFailure);
        }
        return rows;
    }
    private PerfAbRow PerfEquivRow(int frame, Projectile projectile, tk2dBaseSprite sprite, string kind, MeshFilter filter)
    {
        try
        {
            PerfAbRow row = new PerfAbRow();
            row.frame = frame;
            row.spriteKind = kind;
            row.projectileId = projectile == null ? 0 : projectile.GetInstanceID();
            row.spriteId = sprite.GetInstanceID();
            row.filterId = filter == null ? 0 : filter.GetInstanceID();
            row.collectionId = sprite.Collection == null ? -1 : sprite.Collection.GetInstanceID();
            row.childPath = PerfEquivPath(sprite.transform);
            row.rendererEnabled = sprite.renderer != null && sprite.renderer.enabled;
            row.active = sprite.gameObject != null && sprite.gameObject.activeInHierarchy;
            MeshFilter ownFilter = filter;
            if (ownFilter == null) ownFilter = sprite.GetComponent<MeshFilter>();
            row.meshVertexCount = ownFilter == null || ownFilter.sharedMesh == null ? -1 : ownFilter.sharedMesh.vertexCount;
            row.windowOn = pxWindowOn;
            return row;
        }
        catch (Exception)
        {
            return null;
        }
    }

    // equal requires the item to exist on BOTH sides and every final-condition field recorded for
    // it to agree: collection id, renderer.enabled, activeInHierarchy and sharedMesh.vertexCount.
    private void PerfEquivWritePair(Dictionary<string, PerfAbRow> off, Dictionary<string, PerfAbRow> on,
        int frameOff, int frameOn)
    {
        List<string> keys = new List<string>();
        foreach (string key in off.Keys) keys.Add(key);
        foreach (string key in on.Keys) if (!off.ContainsKey(key)) keys.Add(key);
        keys.Sort(StringComparer.Ordinal);
        for (int i = 0; i < keys.Count; i++)
        {
            PerfAbRow a, b;
            bool hasOff = off.TryGetValue(keys[i], out a);
            bool hasOn = on.TryGetValue(keys[i], out b);
            PerfAbRow chosen = hasOff ? a : b;
            bool equal = PerfEqRules.RowEqual(hasOff, hasOn,
                hasOff ? a.collectionId : -1, hasOn ? b.collectionId : -1,
                hasOff && a.rendererEnabled, hasOn && b.rendererEnabled,
                hasOff && a.active, hasOn && b.active,
                hasOff ? a.meshVertexCount : -2, hasOn ? b.meshVertexCount : -2);
            if (!equal) pxDiffRows++;
            if (pxRows == null) continue;
            pxRows.WriteLine(chosen.projectileId.ToString(CultureInfo.InvariantCulture) + "	"
                + chosen.spriteKind + "	" + chosen.childPath + "	"
                + chosen.collectionId.ToString(CultureInfo.InvariantCulture) + "	"
                + (equal ? "1" : "0") + "	"
                + (pxPairsDone + 1).ToString(CultureInfo.InvariantCulture) + "	"
                + (hasOff && hasOn ? "off+on" : hasOff ? "off" : "on") + "	"
                + frameOff.ToString(CultureInfo.InvariantCulture) + "	"
                + frameOn.ToString(CultureInfo.InvariantCulture) + "	"
                + (hasOff ? "1" : "0") + "	" + (hasOn ? "1" : "0") + "	"
                + (hasOff ? a.collectionId : -1).ToString(CultureInfo.InvariantCulture) + "	"
                + (hasOn ? b.collectionId : -1).ToString(CultureInfo.InvariantCulture) + "	"
                + (chosen.rendererEnabled ? "1" : "0") + "	"
                + (chosen.active ? "1" : "0") + "	"
                + chosen.meshVertexCount.ToString(CultureInfo.InvariantCulture));
            pxRowsWritten++;
        }
        if (pxRows != null) pxRows.Flush();
    }

    private long PerfAbScanCount()
    {
        string receipt = PerfAbReceiptLine();
        if (receipt == null) return -1;
        int index = receipt.IndexOf(" scans=", StringComparison.Ordinal);
        if (index < 0) return -1;
        int start = index + 7;
        int end = start;
        while (end < receipt.Length && receipt[end] >= '0' && receipt[end] <= '9') end++;
        long value;
        if (end == start || !long.TryParse(receipt.Substring(start, end - start), NumberStyles.Integer,
            CultureInfo.InvariantCulture, out value)) return -1;
        return value;
    }

    private static string PerfEquivPath(Transform transform)
    {
        List<string> parts = new List<string>();
        Transform current = transform;
        while (current != null && parts.Count < 12)
        {
            parts.Add(current.name + "[" + current.GetSiblingIndex().ToString(CultureInfo.InvariantCulture) + "]");
            current = current.parent;
        }
        parts.Reverse();
        return string.Join("/", parts.ToArray());
    }

    private bool PerfAbTargetRole()
    {
        try
        {
            if (!Property<bool>("IsClient")) return false;
            if (Field<bool>("hosting")) return false;
            return Field<byte>("mySlot") > 0;
        }
        catch (Exception) { return false; }
    }

    private void PerfAbStartSegment(float now)
    {
        paSegmentStart = now;
        paFrames = 0;
        paBulletCounts.Clear();
        paOn = (paSegment % 2) == 1; // A=OFF first (segment 0), then ON/OFF alternating.
        paPatchOk = PerfAbApplyPatch(paOn);
        if (!paPatchOk) paPatchFailures++;
        if (paPatchBlocked) { PerfAbFinish(); return; }
        Log("PERF-AB segment=" + paSegment + " mode=" + (paOn ? "on" : "off") + " patchOk="
            + (paPatchOk ? "1" : "0") + " start=" + now.ToString("F3", CultureInfo.InvariantCulture));
    }

    // Applies one toggle. Returns true only when the product confirms the requested mode AND no
    // blocked reason exists. Every failure keeps type/message in paPatchBlockedReason and is
    // surfaced in the receipt/status; blocked means no further segment rows may be written.
    private bool PerfAbApplyPatch(bool on)
    {
        if (paSetPatchedMethod == null)
        {
            paPatchBlocked = true;
            paPatchBlockedReason = PerfAbRules.PatchFailureReason(true, false, null);
            WritePerfAbStatus(paPatchBlockedReason);
            return false;
        }
        try
        {
            object result = paSetPatchedMethod.Invoke(null, new object[] { on });
            bool ok = result is bool && (bool)result;
            paLastProductReceipt = PerfAbReceiptLine() ?? "";
            paProductReceiptMissing = paReceiptMethod == null;
            if (ok)
            {
                paPatchBlockedReason = "";
                return true;
            }
            string reason = PerfAbRules.PatchFailureReason(false, false, paLastProductReceipt);
            paPatchBlocked = true;
            paPatchBlockedReason = reason;
            WritePerfAbStatus(reason);
            return false;
        }
        catch (Exception e)
        {
            Log("PERF-AB patch-failure " + e);
            paPatchBlocked = true;
            paPatchBlockedReason = "UNCOVERED(p2-patch-invoke-failed)";
            paLastProductReceipt = (paLastProductReceipt ?? "") + " invokeException=" + PerfAbEscape(e.GetType().Name + ": " + e.Message);
            WritePerfAbStatus(paPatchBlockedReason);
            return false;
        }
    }

    private void PerfAbEndSegment(float now)
    {
        if (paPatchBlocked) { PerfAbFinish(); return; }
        float active = now - paSegmentStart;
        int bulletsMedian = PerfAbMedian(paBulletCounts);
        int bulletsMax = PerfAbMax(paBulletCounts);
        if (paSegments != null)
        {
            paSegments.WriteLine(paSegment.ToString(CultureInfo.InvariantCulture) + "\t"
                + (paOn ? "on" : "off") + "\t"
                + paSegmentStart.ToString("F3", CultureInfo.InvariantCulture) + "\t"
                + now.ToString("F3", CultureInfo.InvariantCulture) + "\t"
                + active.ToString("F3", CultureInfo.InvariantCulture) + "\t"
                + paFrames.ToString(CultureInfo.InvariantCulture) + "\t"
                + bulletsMedian.ToString(CultureInfo.InvariantCulture) + "\t"
                + bulletsMax.ToString(CultureInfo.InvariantCulture) + "\t"
                + (paPatchOk ? "1" : "0") + "\t" + paItem);
            paSegments.Flush();
        }
        paSegmentsWritten++;
        Log("PERF-AB segment=" + paSegment + " mode=" + (paOn ? "on" : "off") + " frames=" + paFrames
            + " bulletsMedian=" + bulletsMedian + " patchOk=" + (paPatchOk ? "1" : "0"));
        if (paSegment >= PerfAbSegments - 1)
        {
            PerfAbFinish();
            return;
        }
        paSegment++;
        PerfAbStartSegment(now);
    }

    private void PerfAbFinish()
    {
        if (paFinished) return;
        paFinished = true;
        string blocked = PerfAbRules.FinalBlockedReason(pxBlocked, pxBlockedReason, paPatchBlocked, paPatchBlockedReason);
        try
        {
            if ((paInstalled || pxInstalled || !string.IsNullOrEmpty(blocked)) && paSetPatchedMethod != null)
            {
                try { paSetPatchedMethod.Invoke(null, new object[] { false }); } catch (Exception) { }
            }
            if (!string.IsNullOrEmpty(blocked))
            {
                // B2: blocked is sticky. It is written as the final state and a blocked evidence
                // set (TSV header if no rows + summary + status JSON with the reason and missing
                // items) is persisted; "finished" never overwrites it.
                if (perfAbEquivEnabled || pxInstalled) WritePerfAbEquivBlockedEvidence(blocked);
                WritePerfAbReceipt(blocked);
            }
            else
            {
                if (paInstalled) WritePerfAbReceipt("finished");
                if (pxInstalled)
                {
                    WritePerfAbEquivSummary();
                    WritePerfAbReceipt("finished");
                }
            }
            WritePerfAbStatus(PerfEqRules.FinalState(!string.IsNullOrEmpty(blocked), blocked, true));
        }
        catch (Exception e)
        {
            Log("PERF-AB finish-failure " + e);
        }
        PerfAbCloseWriters();
        Log("PERF-AB finished segments=" + paSegmentsWritten + " patchFailures=" + paPatchFailures
            + " equivPairs=" + pxPairsDone + " equivRows=" + pxRowsWritten + " equivDiffRows=" + pxDiffRows
            + " blocked=" + (blocked ?? ""));
    }

    private string PerfAbReceiptLine()
    {
        if (paReceiptMethod == null) return null;
        try
        {
            object result = paReceiptMethod.Invoke(null, null);
            return result as string;
        }
        catch (Exception) { return null; }
    }

    private void PerfAbCloseWriters()
    {
        try { if (paSegments != null) { paSegments.Flush(); paSegments.Close(); paSegments = null; } } catch (Exception) { }
        try { if (pxRows != null) { pxRows.Flush(); pxRows.Close(); pxRows = null; } } catch (Exception) { }
    }

    private static string PerfEqTsvHeader()
    {
        return "projectileId\t" + "spriteKind\t" + "childPath\t"
            + "collectionId\t" + "equal\t" + "window\t" + "mode\t"
            + "frameOff\t" + "frameOn\t" + "offPresent\t" + "onPresent\t"
            + "offCollectionId\t" + "onCollectionId\t" + "rendererEnabled\t"
            + "activeInHierarchy\t" + "meshVertexCount";
    }

    private string PerfAbMissingEvidence()
    {
        List<string> parts = new List<string>();
        if (pxPairsDone < PerfEqPairs)
            parts.Add("pairs(" + pxPairsDone.ToString(CultureInfo.InvariantCulture) + "/"
                + PerfEqPairs.ToString(CultureInfo.InvariantCulture) + ")");
        if (pxRowsWritten == 0) parts.Add("rows=0");
        if (pxSnapshotFailed) parts.Add("reflection-read-failed");
        if (pxScanMissingWindows > 0) parts.Add("scan-not-observed");
        if (pxEmptyPairs > 0) parts.Add("empty-pairs(" + pxEmptyPairs.ToString(CultureInfo.InvariantCulture) + ")");
        return string.Join(",", parts.ToArray());
    }

    // Actual loaded product identity, independent of the launcher receipt: SHA256 of the assembly
    // file that supplied EtgMultiplayerPlugin. Empty entry methods are then attributable to a wrong DLL.
    private static string paProductHash;
    private static string PerfAbProductHash()
    {
        if (paProductHash != null) return paProductHash;
        try
        {
            string path = typeof(EtgMultiplayerPlugin).Assembly.Location;
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) { paProductHash = "unknown:no-assembly-path"; return paProductHash; }
            using (FileStream stream = File.OpenRead(path))
            using (System.Security.Cryptography.SHA256 sha = System.Security.Cryptography.SHA256.Create())
            {
                byte[] hash = sha.ComputeHash(stream);
                System.Text.StringBuilder text = new System.Text.StringBuilder(hash.Length * 2);
                for (int i = 0; i < hash.Length; i++) text.Append(hash[i].ToString("x2", CultureInfo.InvariantCulture));
                paProductHash = text.ToString();
            }
        }
        catch (Exception e) { paProductHash = "unknown:" + e.GetType().Name; }
        return paProductHash;
    }

    private static string PerfAbEscape(string value)
    {
        if (value == null) return "";
        return value.Replace("\\", "\\\\").Replace("\"", "\\\"");
    }

    // B1/B2 blocked evidence: always a real artifact. The TSV exists (header if no rows), the
    // summary carries state/reflectionFailure, and p2-sprite-equivalence-status.json carries the
    // reason string, the reflected member, the original exception text and the missing items so a
    // reviewer can grep the BLOCKED(...) decision without native output.
    private void WritePerfAbEquivBlockedEvidence(string reason)
    {
        try
        {
            string tsvPath = Path.Combine(output, "p2-sprite-equivalence.tsv");
            if (!File.Exists(tsvPath)) File.WriteAllText(tsvPath, PerfEqTsvHeader());
            string failure = PerfAbEscape(pxSnapshotFailure);
            File.WriteAllText(Path.Combine(output, "p2-sprite-equivalence-summary.json"),
                PerfEqRules.BlockedSummaryJson(reason, pxPairsDone, pxRowsWritten, pxDiffRows, failure));
            File.WriteAllText(Path.Combine(output, "p2-sprite-equivalence-status.json"),
                "{\"schema\":1,\"ticket\":\"#304\",\"state\":\"" + PerfAbEscape(reason) + "\""
                + ",\"blocked\":true,\"zeroDifference\":false"
                + ",\"blockedReason\":\"" + PerfAbEscape(reason) + "\""
                + ",\"reflectionOp\":\"" + PerfAbEscape(pxReflectionOp) + "\""
                + ",\"snapshotFailure\":\"" + failure + "\""
                + ",\"pairsRequested\":" + PerfEqPairs.ToString(CultureInfo.InvariantCulture)
                + ",\"pairsCompared\":" + pxPairsDone.ToString(CultureInfo.InvariantCulture)
                + ",\"rows\":" + pxRowsWritten.ToString(CultureInfo.InvariantCulture)
                + ",\"diffRows\":" + pxDiffRows.ToString(CultureInfo.InvariantCulture)
                + ",\"missingEvidence\":\"" + PerfAbEscape(PerfAbMissingEvidence()) + "\""
                + ",\"productAcceptance\":false}");
        }
        catch (Exception e) { Log("PERF-EQUIV blocked-evidence-failure " + e); }
    }

    private void WritePerfAbEquivSummary()
    {
        bool complete = PerfEqRules.SummaryPass(pxBlocked, pxPairsDone, PerfEqPairs, pxRowsWritten,
            pxEmptyPairs, pxScanMissingWindows, pxDiffRows);
        string state = pxBlocked ? (pxBlockedReason ?? "BLOCKED(p2-equiv)")
            : PerfEqRules.SummaryState(false, complete, pxRowsWritten, pxBlockedReason);
        try
        {
            File.WriteAllText(Path.Combine(output, "p2-sprite-equivalence-summary.json"),
                "{\"schema\":1,\"ticket\":\"#304\",\"mode\":\"P2-off-on-windows\""
                + ",\"windowSeconds\":" + PerfEqWindowSeconds.ToString("F2", CultureInfo.InvariantCulture)
                + ",\"windows\":" + pxWindowIndex.ToString(CultureInfo.InvariantCulture)
                + ",\"pairsRequested\":" + PerfEqPairs.ToString(CultureInfo.InvariantCulture)
                + ",\"pairsCompared\":" + pxPairsDone.ToString(CultureInfo.InvariantCulture)
                + ",\"rows\":" + pxRowsWritten.ToString(CultureInfo.InvariantCulture)
                + ",\"emptyPairs\":" + pxEmptyPairs.ToString(CultureInfo.InvariantCulture)
                + ",\"scanMissingWindows\":" + pxScanMissingWindows.ToString(CultureInfo.InvariantCulture)
                + ",\"diffRows\":" + pxDiffRows.ToString(CultureInfo.InvariantCulture)
                + ",\"state\":\"" + state + "\""
                + ",\"zeroDifference\":" + (complete ? "true" : "false")
                + ",\"productReceipt\":\"" + (PerfAbReceiptLine() ?? "").Replace("\"", "\\\"") + "\""
                + ",\"productAcceptance\":false}");
        }
        catch (Exception e) { Log("PERF-EQUIV summary-failure " + e); }
    }

    private string PerfAbProductReceiptText()
    {
        string receipt = !string.IsNullOrEmpty(paLastProductReceipt) ? paLastProductReceipt : PerfAbReceiptLine();
        if (receipt == null) receipt = paReceiptMethod == null ? "missing:EtgMultiplayerPlugin.PerfP2Receipt" : "unavailable";
        return receipt;
    }

    private bool PerfAbProductReceiptMissing()
    {
        return paProductReceiptMissing || paReceiptMethod == null;
    }

    private void WritePerfAbReceipt(string state)
    {
        try
        {
            string escaped = PerfAbEscape(PerfAbProductReceiptText());
            File.WriteAllText(Path.Combine(output, "perf-ab-receipt.json"),
                "{\"schema\":1,\"state\":\"" + state + "\""
                + ",\"enabled\":" + (perfAbEnabled ? "true" : "false")
                + ",\"equivEnabled\":" + (perfAbEquivEnabled ? "true" : "false")
                + ",\"perfItem\":\"" + paItem + "\""
                + ",\"segmentSeconds\":" + PerfAbSegmentSeconds.ToString("F0", CultureInfo.InvariantCulture)
                + ",\"segmentsRequested\":" + PerfAbSegments.ToString(CultureInfo.InvariantCulture)
                + ",\"segmentsWritten\":" + paSegmentsWritten.ToString(CultureInfo.InvariantCulture)
                + ",\"patchFailures\":" + paPatchFailures.ToString(CultureInfo.InvariantCulture)
                + ",\"segmentsFile\":\"perf-ab-segments.tsv\""
                + ",\"equivFile\":\"p2-sprite-equivalence.tsv\""
                + ",\"equivWindows\":" + pxWindowIndex.ToString(CultureInfo.InvariantCulture)
                + ",\"equivPairs\":" + pxPairsDone.ToString(CultureInfo.InvariantCulture)
                + ",\"equivRows\":" + pxRowsWritten.ToString(CultureInfo.InvariantCulture)
                + ",\"equivDiffRows\":" + pxDiffRows.ToString(CultureInfo.InvariantCulture)
                + ",\"blockedReason\":\"" + PerfAbEscape(PerfAbRules.FinalBlockedReason(pxBlocked, pxBlockedReason, paPatchBlocked, paPatchBlockedReason)) + "\""
                + ",\"snapshotFailure\":\"" + PerfAbEscape(pxSnapshotFailure) + "\""
                + ",\"missingEvidence\":\"" + PerfAbEscape(PerfAbMissingEvidence()) + "\""
                + ",\"productReceipt\":\"" + escaped + "\""
                + ",\"productReceiptMissing\":" + (PerfAbProductReceiptMissing() ? "true" : "false")
                + ",\"productHash\":\"" + PerfAbEscape(PerfAbProductHash()) + "\""
                + ",\"role\":\"" + (role ?? "") + "\"}");
        }
        catch (Exception e) { Log("PERF-AB receipt-failure " + e); }
    }

    private void WritePerfAbStatus(string state)
    {
        try
        {
            // B2: a blocked state is sticky; no later write may turn it into "finished".
            string blockReason = PerfAbRules.FinalBlockedReason(pxBlocked, pxBlockedReason, paPatchBlocked, paPatchBlockedReason);
            if (!string.IsNullOrEmpty(blockReason)) state = blockReason;
            File.WriteAllText(Path.Combine(output, "perf-ab-status.json"),
                "{\"schema\":1,\"state\":\"" + state + "\""
                + ",\"enabled\":" + (perfAbEnabled ? "true" : "false")
                + ",\"equivEnabled\":" + (perfAbEquivEnabled ? "true" : "false")
                + ",\"segment\":" + paSegment.ToString(CultureInfo.InvariantCulture)
                + ",\"mode\":\"" + (paOn ? "on" : "off") + "\""
                + ",\"segmentsWritten\":" + paSegmentsWritten.ToString(CultureInfo.InvariantCulture)
                + ",\"patchFailures\":" + paPatchFailures.ToString(CultureInfo.InvariantCulture)
                + ",\"equivWindow\":" + pxWindowIndex.ToString(CultureInfo.InvariantCulture)
                + ",\"equivPairs\":" + pxPairsDone.ToString(CultureInfo.InvariantCulture)
                + ",\"equivBlockedReason\":\"" + PerfAbEscape(pxBlockedReason) + "\""
                + ",\"equivEmptyPairs\":" + pxEmptyPairs.ToString(CultureInfo.InvariantCulture)
                + ",\"snapshotFailure\":\"" + PerfAbEscape(pxSnapshotFailure) + "\""
                + ",\"blockedReason\":\"" + PerfAbEscape(blockReason) + "\""
                + ",\"productHash\":\"" + PerfAbEscape(PerfAbProductHash()) + "\""
                + ",\"productReceipt\":\"" + PerfAbEscape(PerfAbProductReceiptText()) + "\""
                + ",\"productReceiptMissing\":" + (PerfAbProductReceiptMissing() ? "true" : "false")
                + ",\"missingEvidence\":\"" + PerfAbEscape(PerfAbMissingEvidence()) + "\""
                + ",\"finishedWithBlocked\":" + (pxBlocked || paPatchBlocked ? "true" : "false") + "}");
        }
        catch (Exception) { }
    }

    private static int PerfAbMedian(List<int> values)
    {
        if (values == null || values.Count == 0) return 0;
        List<int> copy = new List<int>(values);
        copy.Sort();
        return copy[copy.Count / 2];
    }

    private static int PerfAbMax(List<int> values)
    {
        int max = 0;
        if (values != null) for (int i = 0; i < values.Count; i++) if (values[i] > max) max = values[i];
        return max;
    }
}
// Pure rules used by the fixture and by the offline harness (extracted verbatim there). Keeping the
// direction/pair-count/summary truth table in one small class makes 0-row, direction and equal-field
// mistakes testable without Unity: even window index = OFF (A), odd = ON (B), a pair closes only on
// the ON window, and zero rows / empty pairs / missing scans can never be a pass.
// Pure P2 A/B decision rules (no Unity types) so the offline gate can prove the blocked/cycle
// semantics without a game: unpatch failure must block with a typed reason and no segment rows.
internal static class PerfAbRules
{
    internal static string PatchFailureReason(bool entryMissing, bool productReturnedOk, string productReceipt)
    {
        if (productReturnedOk) return null;
        if (entryMissing) return "UNCOVERED(p2-patch-entry-missing)";
        if (!string.IsNullOrEmpty(productReceipt) &&
            productReceipt.IndexOf("BLOCKED(p2-unpatch-failed)", System.StringComparison.Ordinal) >= 0)
            return "BLOCKED(p2-unpatch-failed)";
        return "UNCOVERED(p2-install-failed)";
    }

    internal static string FinalBlockedReason(bool equivBlocked, string equivReason, bool patchBlocked, string patchReason)
    {
        if (equivBlocked) return string.IsNullOrEmpty(equivReason) ? "BLOCKED(p2-equiv)" : equivReason;
        if (patchBlocked) return string.IsNullOrEmpty(patchReason) ? "BLOCKED(p2-patch-blocked)" : patchReason;
        return null;
    }

    internal static bool SegmentsWritable(bool patchOk, string blockedReason)
    {
        return patchOk && string.IsNullOrEmpty(blockedReason);
    }

    // 6 segments need 7 toggles (install/off/on/off/on/off/on at boundaries); 0 failures = cycle ok.
    internal static bool CycleOk(int boundaries, int failures)
    {
        return boundaries == 7 && failures == 0;
    }

    // End-to-end segment accounting: a blocked/failed toggle stops the cycle and later boundaries
    // write no rows. failAtSegment = -1 means every toggle succeeds.
    internal static int SimulateSegments(int segments, int failAtSegment)
    {
        int written = 0;
        for (int i = 0; i < segments; i++)
        {
            bool ok = i != failAtSegment;
            string reason = PatchFailureReason(false, ok, ok ? null : "BLOCKED(p2-unpatch-failed)");
            if (!SegmentsWritable(ok, reason)) break;
            written++;
        }
        return written;
    }
}

internal static class PerfEqRules
{
    internal static bool OffWindow(int windowIndex) { return (windowIndex % 2) == 0; }
    internal static bool PairCloses(int windowIndex) { return (windowIndex % 2) == 1; }
    internal static bool RowEqual(bool hasOff, bool hasOn, int offCollection, int onCollection,
        bool offRenderer, bool onRenderer, bool offActive, bool onActive, int offMesh, int onMesh)
    {
        if (hasOff != hasOn) return false;
        if (!hasOff) return true;
        return offCollection == onCollection && offRenderer == onRenderer
            && offActive == onActive && offMesh == onMesh;
    }
    internal static bool SummaryPass(bool blocked, int pairsDone, int pairsRequested, int rows,
        int emptyPairs, int scanMissingWindows, int diffRows)
    {
        return !blocked && pairsRequested > 0 && pairsDone == pairsRequested && rows > 0
            && emptyPairs == 0 && scanMissingWindows == 0 && diffRows == 0;
    }
    internal static string SummaryState(bool blocked, bool complete, int rows, string blockedReason)
    {
        if (blocked) return string.IsNullOrEmpty(blockedReason) ? "BLOCKED(p2-equiv)" : blockedReason;
        if (complete) return "PASS(equivalence)";
        return rows == 0 ? "UNCOVERED(equivalence-no-rows)" : "NOT_READY(equivalence)";
    }
    // B1-a: reflection-failure state is sticky for the whole run: a later successful snapshot
    // must never clear an earlier failure (OFF fails, ON succeeds -> still BLOCKED).
    internal static string StickyReflectionReason(string previous, string currentFailure)
    {
        if (!string.IsNullOrEmpty(currentFailure)) return currentFailure;
        return previous ?? "";
    }
    // B1: an empty reflection table, a failed reflection read or an existing blocked reason is a
    // hard BLOCKED, never an "equivalent" pair. The reason string is written verbatim so that a
    // grep for BLOCKED(empty-snapshot) / BLOCKED(reflection-unavailable:...) finds real evidence.
    internal static string PairBlockedReason(string reflectionReason, int offCount, int onCount,
        string existingReason)
    {
        if (!string.IsNullOrEmpty(existingReason)) return existingReason;
        if (!string.IsNullOrEmpty(reflectionReason)) return reflectionReason;
        if (offCount == 0 && onCount == 0) return "BLOCKED(empty-snapshot)";
        return null;
    }
    // B2: a blocked state is sticky; PerfAbFinish must never overwrite it with "finished".
    internal static string FinalState(bool blocked, string blockedReason, bool finished)
    {
        if (blocked) return string.IsNullOrEmpty(blockedReason) ? "BLOCKED(p2-equiv)" : blockedReason;
        return finished ? "finished" : "installed";
    }
    internal static string BlockedSummaryJson(string reason, int pairsDone, int rows, int diffRows,
        string reflectionFailure)
    {
        return "{\"schema\":1,\"ticket\":\"#304\",\"mode\":\"P2-off-on-windows\",\"state\":\""
            + reason + "\""
            + ",\"pairsCompared\":" + pairsDone + ",\"rows\":" + rows
            + ",\"diffRows\":" + diffRows
            + ",\"reflectionFailure\":\"" + reflectionFailure + "\""
            + ",\"zeroDifference\":false,\"productAcceptance\":false}";
    }
}
