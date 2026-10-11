using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using EtgMultiplayer;

internal static class StatueTrailRuntimeReport
{
    public static int checks, failures;
    public static void Record(bool value, string name)
    {
        checks++;
        if (!value) { failures++; Console.WriteLine("FAIL " + name); }
        else Console.WriteLine("ok   " + name);
    }
}

// Statue combat-trail runtime gate (r87, WORLD-point revision).
//
// Compiles the SHIPPED runtime (src/EtgMultiplayerStatueTrail.cs,
// src/EtgMultiplayerStatueTrailResources.cs, src/EtgMultiplayerStatueTrailGeometry.cs,
// src/EtgMultiplayerStatueTrailWire.cs) against local engine stand-ins and a partial
// plugin fixture, then drives the behaviours a wrong implementation would get wrong:
// the reflection sampler reads the LIVE world-point history, resource admission refuses
// a tree that is not pure renderers BEFORE instantiating, and the client draws the
// host's world points verbatim on a fresh LineRenderer with no double -20.
internal static class StatueTrailRuntimeTests
{
    private static void Check(bool value, string name) { StatueTrailRuntimeReport.Record(value, name); }

    // Builds an authored trail prefab whose single TrailRenderer already carries a live,
    // bent, moving 3-point WORLD history (the host has been emitting).
    private static GameObject BuildAuthoredVfx(float x, float y, float z)
    {
        GameObject root = new GameObject("EyeTrailVFX");
        GameObject child = new GameObject("trail mix");
        child.transform.SetParent(root.transform);
        child.transform.localPosition = new Vector3(x, y, z);
        TrailRenderer tr = child.AddComponent<TrailRenderer>();
        tr.sharedMaterial = new Material { name = "BossStatueEyeTrailMaterial" };
        tr.time = 0.2f; tr.minVertexDistance = 0.1f; tr.startWidth = 0.2f; tr.endWidth = 0.15f; tr.widthMultiplier = 1f;
        tr.positions.Add(new Vector3(0.10f, 1.00f, -16.30f));
        tr.positions.Add(new Vector3(1.00f, 1.50f, -15.90f));   // bent mid point
        tr.positions.Add(new Vector3(2.00f, 1.25f, -16.10f));
        return root;
    }

    public static int Main()
    {
        try
        {
            ReflectionSampler();
            AdmissionGate();
            DrawSeatsWorldPoints();
            MaterialNameMismatch();
            TransientEmptyVsTerminal();
            LevelChangeCleanup();
            PartialSnapshotNotDrawn();
            TombstoneAndCap();
            ResetClearsEverything();
            WrongOwnerIsIgnored();
            MissingNodeIdRejected();
            UnknownIdNeverDrawn();
            ReorderedChunksReassemble();
            DuplicateIdChunkRejected();
            LostChunkNeverDrawn();
            StaleSequenceIgnored();
            MalformedChunkRejected();
            AssemblyGuards();
            NativeEmptyNodes();
            Console.WriteLine("STATUE-TRAIL-RUNTIME " + (StatueTrailRuntimeReport.failures == 0 ? "PASS" : "FAIL")
                + " checks=" + StatueTrailRuntimeReport.checks + " failures=" + StatueTrailRuntimeReport.failures);
            return StatueTrailRuntimeReport.failures == 0 ? 0 : 1;
        }
        catch (Exception error) { Console.WriteLine("FAIL " + error); return 1; }
    }

    // The sampler must resolve m_level / m_currentEyeVfx by reflection and report the
    // authored child's LIVE world points (GetPositions), width curve and material name.
    private static void ReflectionSampler()
    {
        var controller = new GameObject("statue").AddComponent<BossStatueController>();
        GameObject authored = BuildAuthoredVfx(1.75f, 2.9375f, 3.6875f);
        controller.FixtureSetLevel(2);
        controller.FixtureSetEyeVfx(authored);
        Check(StatueTrailResources.LevelOf(controller) == 2, "reflection reads authored level");
        Check(StatueTrailResources.EyeVfxOf(controller) == authored, "reflection reads live eye vfx");
        StatueTrailResources.Node[] nodes; bool visible;
        Check(StatueTrailResources.Sample(controller, out nodes, out visible)
            && visible && nodes.Length == 1, "sampler reports one authored trail");
        Check(nodes != null && nodes[0].PointCount == 3
            && Math.Abs(nodes[0].WorldPoints[3] - 1.00f) < 0.0001f
            && Math.Abs(nodes[0].WorldPoints[4] - 1.50f) < 0.0001f
            && Math.Abs(nodes[0].WorldPoints[5] + 15.90f) < 0.0001f,
            "sample carries the live bent world history verbatim");
        Check(nodes != null && Math.Abs(nodes[0].StartWidth - 0.2f) < 0.0001f
            && Math.Abs(nodes[0].EndWidth - 0.15f) < 0.0001f
            && nodes[0].MaterialKey == "BossStatueEyeTrailMaterial", "sample carries authored width/material name");
        Check(nodes != null && nodes[0].Enabled, "sample reports authored renderer enabled");

        // A renderer the author disabled reports visible == false (transient-empty).
        var disabled = new GameObject("statue3").AddComponent<BossStatueController>();
        disabled.FixtureSetLevel(2);
        GameObject offVfx = BuildAuthoredVfx(0, 0, 3.6875f);
        offVfx.GetComponentInChildren<TrailRenderer>(true).enabled = false;
        disabled.FixtureSetEyeVfx(offVfx);
        Check(StatueTrailResources.Sample(disabled, out nodes, out visible)
            && !visible, "disabled authored renderer reports not-visible");
        var inactive = offVfx.GetComponentInChildren<TrailRenderer>(true);
        inactive.enabled = true; inactive.gameObject.SetActive(false);
        Check(StatueTrailResources.Sample(disabled, out nodes, out visible)
            && !visible && !nodes[0].Enabled, "inactive child cannot report visible");

        var bare = new GameObject("statue2").AddComponent<BossStatueController>();
        bare.FixtureSetLevel(0);
        Check(!StatueTrailResources.Sample(bare, out nodes, out visible)
            && !visible, "no eye vfx reports nothing (pre level-up)");
        Check(StatueTrailResources.LevelOf(null) == -1, "null controller -> level -1");

        // StableId is the same semantic path hash on both sides, never zero.
        Check(StatueTrailResources.StableId("trail mix") == StatueTrailResources.StableId("trail mix")
            && StatueTrailResources.StableId("trail mix") != StatueTrailResources.StableId("trail mix 1"),
            "semantic child path -> stable, distinct id");
        Check(StatueTrailResources.StableId(null) != 0u, "null path never hashes to zero");
    }

    // Admission must accept a pure TrailRenderer tree and refuse any tree carrying a
    // script or a collider BEFORE anything is instantiated, so the client never runs
    // native behaviour.
    private static void AdmissionGate()
    {
        StatueTrailViewAccessor.CheckPureTreeAccepted();
        StatueTrailViewAccessor.CheckScriptTreeRefused();
        StatueTrailViewAccessor.CheckColliderTreeRefused();
    }

    // The client draw must reproduce the host's WORLD points verbatim on a fresh
    // LineRenderer (no double -20), copy the authored widths, set sortingLayerName
    // Foreground and honour the authored enabled flag.
    private static void DrawSeatsWorldPoints()
    {
        StatueTrailHarness harness = StatueTrailHarness.Client();
        harness.Handle(AuthoredFrame(level: 1, seq: 1, visible: true));
        LineRenderer drawn = harness.FirstTrail();
        Check(drawn != null, "client draw produced a fresh line renderer");
        Check(drawn != null && drawn.positionCount == 3
            && Math.Abs(drawn.positions[1].x - 1.00f) < 0.0001f
            && Math.Abs(drawn.positions[1].y - 1.50f) < 0.0001f
            && Math.Abs(drawn.positions[1].z + 15.90f) < 0.0001f, "world points drawn verbatim (bent mid point)");
        Check(drawn != null && Math.Abs(drawn.positions[2].z + 16.10f) < 0.0001f, "no double -20 on world Z");
        Check(drawn != null && drawn.useWorldSpace && drawn.SetPositionsCalls == 1, "world space + single SetPositions");
        Check(harness.StagingParentIsActor, "staging parented to the actor transform");
        Check(drawn != null && Math.Abs(drawn.startWidth - 0.2f) < 0.0001f
            && Math.Abs(drawn.endWidth - 0.15f) < 0.0001f
            && Math.Abs(drawn.widthMultiplier - 1f) < 0.0001f, "authored widths + multiplier applied");
        Check(drawn != null && drawn.sortingLayerName == "Foreground" && drawn.enabled, "foreground layer + enabled");
    }

    // A material *name* hint that disagrees with the cloned renderer fails closed - the
    // client never substitutes a different (generic) material.
    private static void MaterialNameMismatch()
    {
        StatueTrailHarness mismatch = StatueTrailHarness.Client();
        mismatch.Handle(AuthoredFrame(level: 1, seq: 1, visible: true, materialIndex: 1, materials: new[] { "not-the-authored-material" }));
        Check(mismatch.Errors > 0, "material-name mismatch fails closed, no generic substitute");

        StatueTrailHarness matching = StatueTrailHarness.Client();
        matching.Handle(AuthoredFrame(level: 1, seq: 1, visible: true, materialIndex: 1, materials: new[] { "BossStatueEyeTrailMaterial" }));
        Check(matching.Errors == 0 && matching.FirstTrail() != null, "material-name match draws");
    }

    // A visible=false frame hides without error; an explicit zero-trail end frame also
    // stays hidden.
    private static void TransientEmptyVsTerminal()
    {
        StatueTrailHarness harness = StatueTrailHarness.Client();
        harness.Handle(AuthoredFrame(level: 1, seq: 1, visible: false));
        Check(!harness.ViewVisible, "visible=false transient frame hides the tree");
        Check(harness.Errors == 0, "transient hidden frame is not an error");
        harness.Handle(new StatueTrailWire.Frame { Level = 1, Enemy = 51, Sequence = 2, Visible = false });
        Check(!harness.ViewVisible, "explicit zero-trail end frame stays hidden");
        Check(harness.Errors == 0, "explicit end frame is not an error");
        var levelZero = StatueTrailHarness.Client();
        levelZero.Handle(new StatueTrailWire.Frame { Level = 0, Enemy = 51, Sequence = 1, Visible = false });
        Check(levelZero.Errors == 0 && !levelZero.ViewVisible, "empty level zero needs no trail prefab");
    }

    // A level change (a new authored EyeTrailVFX) must rebuild the clone tree; the old
    // staging object is destroyed, so exactly one live view tree remains.
    private static void LevelChangeCleanup()
    {
        StatueTrailHarness harness = StatueTrailHarness.Client();
        harness.Handle(AuthoredFrame(level: 1, seq: 1, visible: true));
        GameObject first = harness.FirstStaging();
        harness.Handle(AuthoredFrame(level: 2, seq: 2, visible: true));
        GameObject second = harness.FirstStaging();
        Check(first != null && second != null && !ReferenceEquals(first, second), "level change rebuilt the tree");
        Check(first != null && first.destroyed, "previous staging clone was destroyed (no leak)");
    }

    // A multipart snapshot must NOT be drawn until every chunk has arrived.
    private static void PartialSnapshotNotDrawn()
    {
        StatueTrailHarness harness = StatueTrailHarness.Client();
        StatueTrailWire.Frame frame = AuthorMultiChunkFrame();
        byte[][] packets = StatueTrailWire.Encode(frame, WireProtocol.Revision);
        Check(packets != null && packets.Length >= 2, "multi-point snapshot split into chunks");
        // Deliver all but the last chunk: nothing may be drawn yet.
        for (int i = 0; i < packets.Length - 1; i++) harness.HandleRaw(packets[i]);
        Check(harness.FirstTrail() == null, "partial snapshot not drawn");
        // Deliver the final chunk: now it draws.
        harness.HandleRaw(packets[packets.Length - 1]);
        Check(harness.FirstTrail() != null, "complete snapshot drawn");
    }

    // A tombstoned enemy and an over-capacity replay are both refused by the transport.
    private static void TombstoneAndCap()
    {
        StatueTrailHarness harness = StatueTrailHarness.Client();
        harness.Plugin.tombstones.Add(51);
        harness.Handle(AuthoredFrame(level: 1, seq: 1, visible: true));
        Check(harness.FirstTrail() == null, "tombstoned enemy is not drawn");
        harness.Plugin.tombstones.Clear();
        for (int i = 0; i < StatueTrailWire.MaxOwners + 3; i++)
            harness.Handle(new StatueTrailWire.Frame { Level = 1, Enemy = (ushort)(1000 + i), Sequence = 1, Visible = true });
        Check(harness.ReplayOwners <= StatueTrailWire.MaxOwners, "replay admits no more than MaxOwners");
    }

    // Reset (room/floor change) must drop every view and clear the replay table.
    private static void ResetClearsEverything()
    {
        StatueTrailHarness harness = StatueTrailHarness.Client();
        harness.Handle(AuthoredFrame(level: 1, seq: 1, visible: true));
        Check(harness.FirstTrail() != null, "pre-reset view exists");
        harness.Clear();
        Check(harness.FirstTrail() == null && harness.ReplayOwners == 0, "reset dropped views + replay");
    }

    // A snapshot naming an actor the client does not own (no seeded EnemyState) must
    // never be drawn - it must not crash or fabricate a view.
    private static void WrongOwnerIsIgnored()
    {
        StatueTrailHarness harness = StatueTrailHarness.Client();
        StatueTrailWire.Frame frame = AuthoredFrame(level: 1, seq: 1, visible: true);
        frame.Enemy = 999;   // no such enemy in enemyStates
        harness.Handle(frame);
        Check(harness.FirstTrail() == null, "frame for unknown owner is not drawn");
        Check(harness.Errors == 0, "unknown owner is silently ignored, not an error");
    }

    // A node whose Id does not correspond to any authored child of the prefab must be
    // rejected at draw time, matching ids exactly - never a best-effort bind.
    private static void MissingNodeIdRejected()
    {
        StatueTrailHarness harness = StatueTrailHarness.Client();
        StatueTrailWire.Frame frame = AuthoredFrame(level: 1, seq: 1, visible: true);
        frame.Trails[0].Id = StatueTrailResources.StableId("trail mix 99");   // not in prefab
        harness.Handle(frame);
        Check(harness.Errors > 0, "node id with no authored child fails closed");
        Check(harness.FirstTrail() == null, "no line renderer seated for a missing node id");
    }

    // The client must draw ONLY the ids the snapshot names: an id absent from the frame
    // is left disabled / zero-length, never drawn from stale data.
    private static void UnknownIdNeverDrawn()
    {
        StatueTrailHarness harness = StatueTrailHarness.Client();
        harness.Handle(AuthoredFrame(level: 1, seq: 1, visible: true));
        StatueTrailWire.Frame partial = AuthoredFrame(level: 1, seq: 2, visible: true);
        partial.Trails = new[] { partial.Trails[0] };   // only id 'trail mix' present
        harness.Handle(partial);
        Check(harness.Errors > 0, "naming a subset of authored ids fails closed");
        int drawn = harness.EnabledTrailCount();
        Check(drawn == 0, "partial authored map leaves no renderer drawn");
    }

    // Chunks delivered out of order must still reassemble to exactly the authored
    // snapshot (the encoder sorts nodes so order cannot change the drawn result).
    private static void ReorderedChunksReassemble()
    {
        StatueTrailHarness harness = StatueTrailHarness.Client();
        StatueTrailWire.Frame frame = AuthorMultiChunkFrame();
        byte[][] packets = StatueTrailWire.Encode(frame, WireProtocol.Revision);
        Check(packets != null && packets.Length >= 2, "reorder fixture is genuinely multipart");
        for (int i = packets.Length - 1; i >= 0; i--) harness.HandleRaw(packets[i]);
        Check(harness.FirstTrail() != null, "reversed chunk order still draws the snapshot");
        Check(harness.Errors == 0, "reordered chunks are not an error");
    }

    // A duplicate chunk (same index delivered twice) must not corrupt the reassembly;
    // the assembler stores by index so the second copy is idempotent.
    private static void DuplicateIdChunkRejected()
    {
        StatueTrailHarness harness = StatueTrailHarness.Client();
        StatueTrailWire.Frame frame = AuthorMultiChunkFrame();
        byte[][] packets = StatueTrailWire.Encode(frame, WireProtocol.Revision);
        for (int i = 0; i < packets.Length; i++) harness.HandleRaw(packets[i]);
        harness.HandleRaw(packets[0]);   // resend chunk 0 (same sequence)
        Check(harness.Errors == 0, "duplicate chunk of an applied sequence is ignored, not an error");
        Check(harness.FirstTrail() != null, "snapshot remains drawn after a duplicate chunk");
    }

    // If a chunk never arrives the snapshot must never be drawn - no partial ribbon.
    private static void LostChunkNeverDrawn()
    {
        StatueTrailHarness harness = StatueTrailHarness.Client();
        StatueTrailWire.Frame frame = AuthorMultiChunkFrame();
        byte[][] packets = StatueTrailWire.Encode(frame, WireProtocol.Revision);
        // Deliver all but the FIRST chunk and never the missing one.
        for (int i = 1; i < packets.Length; i++) harness.HandleRaw(packets[i]);
        Check(harness.FirstTrail() == null, "a lost chunk leaves the snapshot undrawn");
    }

    // An older sequence arriving after a newer one was applied must be ignored
    // (monotonic), even if it would otherwise be valid.
    private static void StaleSequenceIgnored()
    {
        StatueTrailHarness harness = StatueTrailHarness.Client();
        harness.Handle(AuthoredFrame(level: 1, seq: 10, visible: true));
        LineRenderer drawn = harness.FirstTrail();
        Check(drawn != null, "newer sequence drawn first");
        StatueTrailWire.Frame stale = AuthoredFrame(level: 1, seq: 4, visible: false);
        harness.Handle(stale);   // older -> must be ignored, no hidden flip
        Check(harness.FirstTrail() != null && harness.ViewVisible, "older sequence does not overwrite newer state");
        Check(harness.Errors == 0, "older sequence ignored without error");
    }

    // A chunk whose header is structurally corrupt (bad variant / bad length) must be
    // dropped before it can enter the assembler.
    private static void MalformedChunkRejected()
    {
        StatueTrailHarness harness = StatueTrailHarness.Client();
        StatueTrailWire.Frame frame = AuthoredFrame(level: 1, seq: 1, visible: true);
        byte[][] packets = StatueTrailWire.Encode(frame, WireProtocol.Revision);
        byte[] malformed = (byte[])packets[0].Clone();
        malformed[5] = 0x09;   // wrong variant byte
        harness.HandleRaw(malformed);
        Check(harness.FirstTrail() == null, "malformed chunk never seats a view");
        Check(harness.Errors == 0, "malformed chunk is dropped silently (no throw)");
    }

    private static StatueTrailWire.Frame AuthoredFrame(byte level, uint seq, bool visible,
        uint materialIndex = 0, string[] materials = null)
    {
        var result = new StatueTrailWire.Frame
        {
            Level = level, Enemy = 51, Sequence = seq, Visible = visible,
            Materials = materials ?? new string[0],
            Trails = new[] { new StatueTrailWire.TrailNode {
                Id = StatueTrailResources.StableId("trail mix"),
                WorldPoints = new[] { 0.10f, 1.00f, -16.30f, 1.00f, 1.50f, -15.90f, 2.00f, 1.25f, -16.10f },
                MaterialIndex = materialIndex, Enabled = true,
                StartWidth = 0.2f, EndWidth = 0.15f, WidthMultiplier = 1f } }
        };
        var nodes = new List<StatueTrailWire.TrailNode>(result.Trails);
        for (int i = 1; i < 4; i++) nodes.Add(new StatueTrailWire.TrailNode {
            Id = StatueTrailResources.StableId("trail mix " + i), WorldPoints = new float[0],
            Enabled = false, StartWidth = .2f, EndWidth = .15f, WidthMultiplier = 1f });
        result.Trails = nodes.ToArray();
        return result;
    }

    private static void NativeEmptyNodes()
    {
        var host = StatueTrailHarness.Client();
        var frame = host.SampleNative();
        Check(frame.Trails.Length == 4 && frame.Trails[1].PointCount == 0,
            "native sample preserves zero-point authored nodes");
        var client = StatueTrailHarness.Client(); client.Handle(frame);
        Check(client.Errors == 0 && client.FirstTrail() != null,
            "actual native sample to wire to full authored view succeeds");
    }

    private static void AssemblyGuards()
    {
        var h = StatueTrailHarness.Client();
        var frame = AuthorMultiChunkFrame();
        frame.Materials = new[] { "BossStatueEyeTrailMaterial" };
        foreach (var node in frame.Trails) node.MaterialIndex = 1;
        var packets = StatueTrailWire.Encode(frame, WireProtocol.Revision);
        foreach (var packet in packets) h.HandleRaw(packet);
        Check(h.Errors == 0 && h.FirstTrail() != null, "first chunk material table survives later chunks");
        h = StatueTrailHarness.Client();
        for (int i = packets.Length - 1; i >= 0; i--) h.HandleRaw(packets[i]);
        Check(h.Errors == 0 && h.FirstTrail() != null, "first chunk material table survives reverse arrival");
        foreach (int offset in new[] { 6, 14, 15 })
        {
            h = StatueTrailHarness.Client();
            h.HandleRaw(packets[0]);
            var other = (byte[])packets[1].Clone();
            other[offset] = offset == 6 ? (byte)3 : (byte)(other[offset] ^ 1);
            h.HandleRaw(other);
            for (int i = 2; i < packets.Length; i++) h.HandleRaw(packets[i]);
            Check(h.FirstTrail() == null && h.ReplayOwners == 0, "mixed multipart header rejected at " + offset);
        }
        h = StatueTrailHarness.Client();
        for (ushort id = 100; id < 300; id++)
        {
            frame.Enemy = id;
            h.HandleRaw(StatueTrailWire.Encode(frame, WireProtocol.Revision)[0]);
        }
        Check(h.PendingOwners == StatueTrailWire.MaxOwners && h.ViewOwners == 0,
            "partial flood cannot allocate views or exceed pending cap");
        h.Tick(Time.unscaledTime + StatueTrailWire.StaleAfter + .01f);
        Check(h.PendingOwners == 0 && h.ViewOwners == 0, "partial-only owners expire without replay entry");
        frame.Enemy = 51; packets = StatueTrailWire.Encode(frame, WireProtocol.Revision);
        h.Plugin.tombstones.Add(51); h.Receive(packets[0]);
        Check(h.PendingOwners == 0, "tombstone rejected before partial allocation");
        h.Plugin.tombstones.Clear(); h.HandleRaw(packets[0]); h.Clear();
        Check(h.PendingOwners == 0, "world reset clears partial assembly");
        var malformed = (byte[])packets[0].Clone(); malformed[17] = 255;
        h.HandleRaw(malformed);
        Check(h.PendingOwners == 0, "chunk count bounded by authored node count");
    }

    // Four nodes of 50 points each (200 points, under MaxPointBytes) require
    // more than one datagram, so the snapshot is genuinely multipart.
    private static StatueTrailWire.Frame AuthorMultiChunkFrame()
    {
        StatueTrailWire.TrailNode[] nodes = new StatueTrailWire.TrailNode[StatueTrailWire.MaxTrails];
        for (int n = 0; n < nodes.Length; n++)
        {
            float[] points = new float[50 * 3];
            for (int p = 0; p < 50; p++)
            {
                points[p * 3] = p * 0.1f; points[p * 3 + 1] = 1f; points[p * 3 + 2] = -16f;
            }
            nodes[n] = new StatueTrailWire.TrailNode {
                Id = StatueTrailResources.StableId(n == 0 ? "trail mix" : "trail mix " + n), WorldPoints = points, Enabled = true,
                StartWidth = 0.2f, EndWidth = 0.15f, WidthMultiplier = 1f };
        }
        return new StatueTrailWire.Frame
        {
            Level = 1, Enemy = 51, Sequence = 1, Visible = true,
            Trails = nodes
        };
    }
}
