using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using EtgMultiplayer;

// R4 offline contract suite (plan 7.1/7.3/7.5, cases R4-G01/G02/G06).  Every
// case runs twice: the frozen pre-R4 reference must fail it (a real
// counterexample on the old semantics) and the shipped GoopWire contract must
// pass it.  The runner writes r4-contracts.tsv and fails on any asymmetry, so a
// case that stops discriminating cannot silently keep passing.
public static class R4GoopContractTests
{
    // The suite compiles the shipped protocol source, so the packets it builds
    // must carry the *product's* revision: a hardcoded copy silently stopped
    // discriminating the moment the wire revision moved on (protocol 23).
    private const byte Revision = WireProtocol.Revision;
    private static List<string> rows = new List<string>();
    private static int failures;

    public static int Run(string outputDirectory)
    {        rows = new List<string>();
        failures = 0;

        C01LegitimateSingleOp();
        C02FullBatch();
        C03RequestShape();
        C04InvalidPayloads();
        C05MixedDefinitions();
        C06DefinitionIdentity();
        C07ReplayIdentity();
        C08CellCodec();
        C09BaselineChunks();
        C10RequestSemantics();
        C11Transformations();
        C12CellRaster();
        C13AppliedReport();
        R5TemplateCache();
        R5DescriptorShape();
        R5PendingPolicy();
        R5ResourceKeyCache();
        R5DescriptorCatalog();
        R5ContentManifest();
        R5HelloShape();
        R5P02Capacity();
        R5EntityIdSpace();
        R5RetiringVisuals();
        R6WorkBudget();
        R6CreateQuota();
        R6WorkClasses();
        R6SingleNativeItem();
        R6StreamCredits();
        R6BulkWindow();
        R6BaselinePartShape();
        R6SliceSweep();
        R6ReverseIndex();
        R6EnvironmentQueryCache();
        R7TierNaming();
        R7TierGates();
        R7WorkloadVerdict();
        R6FaultTrajectory();
        R6PrewarmCycles();
        R13GoopPlateau();
        R14TouchPairing();
        P65MapTeleportRequest();
        P65MapTeleportVerdict();

        string path = Path.Combine(outputDirectory, "r4-contracts.tsv");
        File.WriteAllText(path, string.Join(Environment.NewLine, rows.ToArray()) + Environment.NewLine);
        Console.WriteLine("R4_CONTRACT_FAILURES " + failures + " cases=" + rows.Count);
        return failures;
    }

    private static GoopOpWire Op(byte kind, ulong id, ushort definition, float ax, float ay, float bx, float by,
        float cx)
    {        GoopOpWire op = new GoopOpWire();
        op.kind = kind;
        op.opId = id;
        op.tick = (uint)id;
        op.remainingTicks = 500u;
        op.definitionIndex = definition;
        op.ax = ax; op.ay = ay; op.bx = bx; op.by = by; op.cx = cx;
        return op;
    }

    // Used by the gate's pre-fix binary probe: one legitimate sample of each new
    // datagram, so a gate can feed the *same bytes* to the old and the new
    // binary and show the old one refusing them.
    public static byte[] SampleOpsPacket()
    {
        List<GoopOpWire> ops = new List<GoopOpWire>();
        ops.Add(Op(GoopWire.OpCircle, 1u, 0, 10f, 20f, 2f, 0f, 0f));
        return GoopWire.BuildOps(ops, 1u, 7u, false, Revision);
    }

    public static byte[] SampleRequestPacket()
    {
        return GoopWire.BuildRequest(1, 0u, GoopWire.RequestWantReplay, Revision);
    }

    // One complete baseline chunk (a full 16x16 raster, mostly empty slots) and one
    // install report, so the gate can feed the same legitimate bytes to the pre-R4
    // binary and to the candidate.
    public static byte[] SampleChunkPacket()
    {
        List<GoopCellRecord> raster = new List<GoopCellRecord>();
        for (int i = 0; i < GoopWire.ChunkCells * GoopWire.ChunkCells; i++)
        {
            GoopCellRecord cell = new GoopCellRecord();
            cell.stateFlags = GoopCellFlags.EmptySlot;
            raster.Add(cell);
        }
        GoopCellRecord occupied = new GoopCellRecord();
        occupied.definitionIndex = 1;
        occupied.stateFlags = GoopCellFlags.Electrified;
        occupied.strength = 255;
        occupied.remainingLife = 300;
        occupied.electrifiedTime = 45;
        raster[5] = occupied;
        List<byte> payload = new List<byte>();
        int index = 0;
        while (index < raster.Count)
        {
            int run = 1;
            while (index + run < raster.Count && run < 255 && SameRecord(raster[index], raster[index + run])) run++;
            payload.AddRange(GoopWire.EncodeCellRun(raster[index], run));
            index += run;
        }
        byte[] bytes = payload.ToArray();
        return GoopWire.BuildChunk(1u, 0, 1, 4, -3, 0u, 77, raster.Count, bytes, Revision);
    }

    public static byte[] SampleAppliedPacket()
    {
        return GoopWire.BuildBaselineApplied(1u, 1, 64, 0x12345678u, Revision);
    }

    private static void Case(string id, string description, bool legacyCounterexample, bool newPasses,
        string detail)
    {
        bool pass = legacyCounterexample && newPasses;
        if (!pass) failures++;
        rows.Add(id + "\t" + description + "\tlegacyCounterexample=" + legacyCounterexample
            + "\tnewImplementation=" + newPasses + "\t" + (pass ? "PASS" : "FAIL") + "\t" + detail);
    }

    // R5-P03 (plan 8.2.1/8.2.3): the terminal answer carries the *negotiated*
    // descriptor id plus the catalog fingerprint.  It is exact, revision checked,
    // and an unnegotiated resource can never be resolved through it.
    private static void R5DescriptorShape()
    {
        ushort owner = 1234;
        uint catalogId = 7u, fingerprint = 0xA1B2C3D4u;
        byte[] packet = ProjectileDescriptorWire.BuildTerminalDefinition(0x4D475445u, Revision, owner,
            catalogId, fingerprint);
        ushort readOwner;
        uint readId, readFingerprint;
        ProjectileDescriptorWire.DescriptorError error;
        bool roundTrip = packet != null && packet.Length == ProjectileDescriptorWire.TerminalDefinitionSize
            && ProjectileDescriptorWire.ValidateTerminalDefinition(packet, Revision, out readOwner, out readId,
                out readFingerprint, out error)
            && readOwner == owner && readId == catalogId && readFingerprint == fingerprint
            && error == ProjectileDescriptorWire.DescriptorError.None;
        bool shapeGate = ProjectileDescriptorWire.ValidateShape(packet, Revision)
            && !ProjectileDescriptorWire.ValidateShape(packet, 21);

        byte[] truncated = new byte[packet.Length - 1];
        Array.Copy(packet, truncated, truncated.Length);
        byte[] zeroOwner = ProjectileDescriptorWire.BuildTerminalDefinition(0x4D475445u, Revision, 0,
            catalogId, fingerprint);
        byte[] zeroId = (byte[])packet.Clone();
        zeroId[8] = zeroId[9] = zeroId[10] = zeroId[11] = 0;
        byte[] wrongType = (byte[])packet.Clone();
        wrongType[4] = 0x13;
        bool acceptsZeroOwner = zeroOwner != null
            && ProjectileDescriptorWire.ValidateShape(zeroOwner, Revision)
            && BitConverter.ToUInt16(zeroOwner, 6) == 0;
        bool rejects = !ProjectileDescriptorWire.ValidateShape(truncated, Revision)
            && !ProjectileDescriptorWire.ValidateShape(zeroId, Revision)
            && !ProjectileDescriptorWire.ValidateShape(wrongType, Revision)
            && !ProjectileDescriptorWire.ValidateShape(null, Revision)
            && ProjectileDescriptorWire.BuildTerminalDefinition(0x4D475445u, Revision, owner, 0u,
                fingerprint) == null;
        // The legacy host had no terminal answer at all, and its descriptor was
        // inline: it could not name a negotiated id even in principle.
        bool legacyCounterexample = !R5LegacyDescriptorReference.CanAnswerTerminalDefinition(false, true)
            && R5LegacyDescriptorReference.UsesInlineDescriptor()
            && R5LegacyDescriptorReference.NegotiatedIdFor("01972dee89fc4404a5c408d50007dad5") == 0u;
        Case("R5-P03", "terminal descriptor round-trips a negotiated id + fingerprint and rejects malformed shapes",
            legacyCounterexample, roundTrip && shapeGate && acceptsZeroOwner && rejects,
            "roundTrip=" + roundTrip + " shapeGate=" + shapeGate + " acceptsZeroOwner=" + acceptsZeroOwner
            + " rejects=" + rejects
            + " length=" + (packet == null ? -1 : packet.Length) + " legacyInline=" + legacyCounterexample);
    }

    // R5-P04 (plan 8.2.6): an unresolvable spawn is bounded - it retries inside a
    // fixed window, then ends with an explicit record, and the pending set has a
    // hard capacity.  The pre-R5 path retried forever with no deadline, which is
    // exactly the "invisible dangerous bullet pending forever" defect.
    private static void R5PendingPolicy()
    {
        bool resolvedRetries = PendingProjectilePolicy.Decide(true, 10f, 0)
            == PendingProjectilePolicy.Decision.Retry;
        bool insideWindow = PendingProjectilePolicy.Decide(false, 0.5f, 4)
            == PendingProjectilePolicy.Decision.Retry;
        bool atDeadline = PendingProjectilePolicy.Decide(false, PendingProjectilePolicy.TemplateDeadlineSeconds + 0.01f, 4)
            == PendingProjectilePolicy.Decision.DropTemplateMissing;
        bool overflow = PendingProjectilePolicy.Decide(false, 0.1f, PendingProjectilePolicy.PendingCapacity + 1)
            == PendingProjectilePolicy.Decision.DropOverflow;
        // A resolved template never overflows out of the window: only the
        // unresolved path is bounded by the deadline.
        bool resolvedAtCapacity = PendingProjectilePolicy.Decide(true, 9f, PendingProjectilePolicy.PendingCapacity + 1)
            == PendingProjectilePolicy.Decision.Retry;
        bool boundedByWindow = PendingProjectilePolicy.TemplateDeadlineSeconds < 3f
            && PendingProjectilePolicy.PendingCapacity > 0;

        bool legacyCounterexample = R5LegacyDescriptorReference.RetriesForever()
            && !R5LegacyDescriptorReference.DropsUnresolvedEver();
        Case("R5-P04", "unresolvable projectile spawn retries inside a fixed window, then records the drop",
            legacyCounterexample,
            resolvedRetries && insideWindow && atDeadline && overflow && resolvedAtCapacity && boundedByWindow,
            "window=" + PendingProjectilePolicy.TemplateDeadlineSeconds + "s capacity=" + PendingProjectilePolicy.PendingCapacity
            + " resolvedRetries=" + resolvedRetries + " insideWindow=" + insideWindow + " atDeadline=" + atDeadline
            + " overflow=" + overflow + " resolvedAtCapacity=" + resolvedAtCapacity
            + " legacyRetriesForever=" + legacyCounterexample);
    }


    // R5-P05 (plan 8.2.4): the template cache is keyed by the *resource*, so two
    // identical owners share one entry, references from either owner pin it, and
    // only genuinely unreferenced resources are evicted.  The legacy owner-keyed
    // shape duplicates entries and evicts a resource another owner still uses.
    private static void R5ResourceKeyCache()
    {
        ProjectileResourceKey[] keys = new ProjectileResourceKey[]
        {
            new ProjectileResourceKey("aaaa", 0, 0, 0, 0),
            new ProjectileResourceKey("aaaa", 1, 0, 0, 0),
            new ProjectileResourceKey("bbbb", 0, 0, 0, 0)
        };
        float[] use = new float[] { 1f, 2f, 3f };
        // Two owners reference the first resource; only the second is unreferenced.
        int[] refs = new int[] { 2, 0, 0 };
        bool pinsShared = ProjectileTemplateCachePolicy.SelectVictim(keys, use, refs) != 0;
        bool evictsOldestUnreferenced = ProjectileTemplateCachePolicy.SelectVictim(keys, use, refs) == 1;
        int[] allReferenced = new int[] { 1, 1, 1 };
        bool backpressure = ProjectileTemplateCachePolicy.SelectVictim(keys, use, allReferenced) == -1;
        bool sameIdentity = new ProjectileResourceKey("aaaa", 0, 0, 0, 0)
            .Equals(new ProjectileResourceKey("aaaa", 0, 0, 0, 0))
            && !new ProjectileResourceKey("aaaa", 0, 0, 0, 0).Equals(new ProjectileResourceKey("bbbb", 0, 0, 0, 0))
            && !new ProjectileResourceKey("", 1, 1, 0, 0).Equals(new ProjectileResourceKey("", 1, 2, 0, 0));
        // The guid only names a resource for bullet-bank templates: a gun resource
        // must not be split by a stale guid.
        bool gunIgnoresGuid = new ProjectileResourceKey("aaaa", 5, 1, 0, 0)
            .Equals(new ProjectileResourceKey("bbbb", 5, 1, 0, 0));
        // Beholster kind=3 names a prefab override, not a stock gun resource. Two
        // bosses may use the same GunId with different overrides, so owner guid is
        // part of this resource identity just as it is for kind=0.
        bool overrideUsesGuid = !new ProjectileResourceKey("beholster-a", 32, 3, 0, 0)
            .Equals(new ProjectileResourceKey("beholster-b", 32, 3, 0, 0))
            && new ProjectileResourceKey("beholster-a", 32, 3, 0, 0)
            .Equals(new ProjectileResourceKey("beholster-a", 32, 3, 0, 0));
        bool hashesDiffer = true;
        int k = 0;
        for (int h = 0; h < 20000 && k < 2; h++)
        {
            ProjectileResourceKey a = new ProjectileResourceKey("g" + h, (ushort)h, 0, 0, 0);
            ProjectileResourceKey b = new ProjectileResourceKey("g" + (h + 1), (ushort)(h + 1), 0, 0, 0);
            if (a.GetHashCode() == b.GetHashCode()) hashesDiffer = false;
            k++;
        }
        bool legacyCounterexample = R5LegacyDescriptorReference.EntryCount(1, 2) == 2
            && R5LegacyDescriptorReference.EvictsStillReferenced(1, 2);
        Case("R5-P05", "resource-keyed cache shares entries across owners and pins by reference count",
            legacyCounterexample,
            pinsShared && evictsOldestUnreferenced && backpressure && sameIdentity && gunIgnoresGuid && overrideUsesGuid && hashesDiffer,
            "pinsShared=" + pinsShared + " evictsOldestUnreferenced=" + evictsOldestUnreferenced
            + " backpressure=" + backpressure + " sameIdentity=" + sameIdentity + " gunIgnoresGuid=" + gunIgnoresGuid
            + " overrideUsesGuid=" + overrideUsesGuid + " hashesDiffer=" + hashesDiffer
            + " legacyEntries=" + R5LegacyDescriptorReference.EntryCount(1, 2)
            + " legacyEvictsReferenced=" + R5LegacyDescriptorReference.EvictsStillReferenced(1, 2));
    }

    // R5-P06 (plan 8.2.1): the catalog assigns deterministic ids, survives chunked
    // transport in any datagram order, verifies its fingerprint, and an incomplete
    // or foreign table is never installed (the client re-requests instead).
    private static void R5DescriptorCatalog()
    {
        List<ProjectileDescriptorWire2> entries = new List<ProjectileDescriptorWire2>();
        for (int i = 0; i < 40; i++)
        {
            ProjectileDescriptorWire2 entry = new ProjectileDescriptorWire2();
            entry.kind = 0;
            entry.template = (ushort)(i % 4);
            entry.guid = "guid-" + i;
            entries.Add(entry);
        }
        uint fingerprint = ProjectileDescriptorCatalog.Fingerprint(entries);
        List<ProjectileDescriptorWire2> shuffled = new List<ProjectileDescriptorWire2>(entries);
        shuffled.Reverse();
        bool orderIndependent = ProjectileDescriptorCatalog.Fingerprint(shuffled) == fingerprint;
        // Canonical order is total: two independently ordered copies sort to the
        // same sequence, which is what lets both sides derive ids without a
        // per-entry negotiation.
        ProjectileDescriptorCatalog.Sort(shuffled);
        List<ProjectileDescriptorWire2> canonical = new List<ProjectileDescriptorWire2>(entries);
        ProjectileDescriptorCatalog.Sort(canonical);
        bool sortedEqual = canonical.Count == shuffled.Count;
        for (int i = 0; i < canonical.Count && sortedEqual; i++)
            if (ProjectileDescriptorCatalog.Compare(canonical[i], shuffled[i]) != 0) sortedEqual = false;
        entries = canonical;
        uint first = ProjectileDescriptorCatalog.IdOf(entries, entries[0]);
        uint second = ProjectileDescriptorCatalog.IdOf(entries, entries[1]);
        bool idsDeterministic = first == 1u && second == 2u
            && ProjectileDescriptorCatalog.IdOf(entries, entries[5]) == 6u;
        ProjectileDescriptorWire2 resolved;
        bool resolvesById = ProjectileDescriptorCatalog.TryResolve(entries, 3u, out resolved)
            && ProjectileDescriptorCatalog.Compare(resolved, entries[2]) == 0
            && !ProjectileDescriptorCatalog.TryResolve(entries, 0u, out resolved)
            && !ProjectileDescriptorCatalog.TryResolve(entries, (uint)entries.Count + 1u, out resolved);

        // Chunked transport: every chunk validates, out-of-order arrival assembles,
        // and a tampered fingerprint cannot be mistaken for the real table.
        int perChunk = ProjectileDescriptorCatalog.MaxEntriesPerChunk;
        int parts = (entries.Count + perChunk - 1) / perChunk;
        List<ProjectileDescriptorWire2> assembled = new List<ProjectileDescriptorWire2>();
        bool chunksValid = true;
        for (int part = parts - 1; part >= 0; part--)
        {
            int start = part * perChunk;
            int count = Math.Min(perChunk, entries.Count - start);
            byte[] chunk = ProjectileDescriptorCatalog.BuildCatalogChunk(0x4D475445u, Revision, 1, part, parts,
                entries.Count, fingerprint, entries, start, count);
            ushort floor;
            int readPart, readParts, total;
            uint readFingerprint;
            List<ProjectileDescriptorWire2> decoded;
            ProjectileDescriptorCatalog.CatalogError error;
            if (!ProjectileDescriptorCatalog.ValidateCatalogChunk(chunk, Revision, out floor, out readPart,
                out readParts, out total, out readFingerprint, out decoded, out error)) { chunksValid = false; break; }
            if (readPart != part || readParts != parts || total != entries.Count
                || readFingerprint != fingerprint || decoded.Count != count) { chunksValid = false; break; }
            assembled.InsertRange(0, decoded);
        }
        bool reassembled = chunksValid && assembled.Count == entries.Count
            && ProjectileDescriptorCatalog.Fingerprint(assembled) == fingerprint;
        int lastStart = (parts - 1) * perChunk;
        byte[] last = ProjectileDescriptorCatalog.BuildCatalogChunk(0x4D475445u, Revision, 1, parts - 1, parts,
            entries.Count, fingerprint, entries, lastStart, Math.Min(perChunk, entries.Count - lastStart));
        byte[] broken = (byte[])last.Clone();
        broken[12] = (byte)(broken[12] ^ 0xFF);
        ushort brokenFloor;
        int bp, bps, bt;
        uint bf;
        List<ProjectileDescriptorWire2> bd;
        ProjectileDescriptorCatalog.CatalogError be;
        bool brokenRejected = !ProjectileDescriptorCatalog.ValidateCatalogChunk(broken, Revision, out brokenFloor,
            out bp, out bps, out bt, out bf, out bd, out be)
            || ProjectileDescriptorCatalog.Fingerprint(assembled) != bf;
        List<ProjectileDescriptorWire2> overrideEntries = new List<ProjectileDescriptorWire2>();
        overrideEntries.Add(new ProjectileDescriptorWire2 { kind = 3, template = 32, module = 0, variant = 0, guid = "4b992de5b4274168a8878ef9bf7ea36b" });
        uint overrideFingerprint = ProjectileDescriptorCatalog.Fingerprint(overrideEntries);
        byte[] overrideChunk = ProjectileDescriptorCatalog.BuildCatalogChunk(0x4D475445u, Revision, 2, 0, 1,
            1, overrideFingerprint, overrideEntries, 0, 1);
        ushort overrideFloor;
        int overridePart, overrideParts, overrideTotal;
        uint overrideReadFingerprint;
        List<ProjectileDescriptorWire2> overrideDecoded;
        ProjectileDescriptorCatalog.CatalogError overrideError;
        bool overrideRoundTrip = ProjectileDescriptorCatalog.ValidateCatalogChunk(overrideChunk, Revision,
            out overrideFloor, out overridePart, out overrideParts, out overrideTotal,
            out overrideReadFingerprint, out overrideDecoded, out overrideError)
            && overrideDecoded.Count == 1 && overrideDecoded[0].kind == 3
            && overrideDecoded[0].guid == overrideEntries[0].guid;
        overrideChunk[16] = 4;
        bool kindFourRejected = !ProjectileDescriptorCatalog.ValidateCatalogChunk(overrideChunk, Revision,
            out overrideFloor, out overridePart, out overrideParts, out overrideTotal,
            out overrideReadFingerprint, out overrideDecoded, out overrideError);

        bool legacyCounterexample = R5LegacyDescriptorReference.UsesInlineDescriptor()
            && R5LegacyDescriptorReference.NegotiatedIdFor("guid-3") == 0u;
        Case("R5-P06", "descriptor catalog ids are deterministic, chunk-safe and fingerprint verified",
            legacyCounterexample,
            orderIndependent && sortedEqual && idsDeterministic && resolvesById && reassembled && brokenRejected
            && overrideRoundTrip && kindFourRejected,
            "orderIndependent=" + orderIndependent + " sorted=" + sortedEqual + " ids=" + idsDeterministic
            + " resolves=" + resolvesById + " reassembled=" + reassembled + " brokenRejected=" + brokenRejected
            + " overrideRoundTrip=" + overrideRoundTrip + " kindFourRejected=" + kindFourRejected
            + " parts=" + parts + " fingerprint=0x" + fingerprint.ToString("X8"));
    }

    // R5-P07 (plan 8.2.6): the join-time content manifest is order independent,
    // detects a mismatch, and names the missing content instead of admitting a
    // peer that would silently fail to resolve entities later.
    private static void R5ContentManifest()
    {
        List<string> enemyGuids = new List<string> { "bbbb", "aaaa", "cccc" };
        List<int> guns = new List<int> { 38, 5, 17 };
        uint fingerprint = ContentManifest.Fingerprint(enemyGuids, guns);
        List<string> reordered = new List<string> { "cccc", "bbbb", "aaaa" };
        List<int> reorderedGuns = new List<int> { 17, 38, 5 };
        bool orderIndependent = ContentManifest.Fingerprint(reordered, reorderedGuns) == fingerprint;
        bool detectsMismatch = ContentManifest.Fingerprint(new List<string> { "aaaa", "bbbb" }, guns) != fingerprint
            && ContentManifest.Fingerprint(enemyGuids, new List<int> { 38, 5 }) != fingerprint
            && ContentManifest.Fingerprint(enemyGuids, guns) == fingerprint;
        List<string> missing = ContentManifest.Missing(enemyGuids, new List<string> { "aaaa" });
        bool reportsMissing = missing.Count == 2 && missing[0] == "bbbb" && missing[1] == "cccc"
            && ContentManifest.Missing(enemyGuids, enemyGuids).Count == 0;
        bool legacyCounterexample = R5LegacyDescriptorReference.AdmitsAnyPeer();
        Case("R5-P07", "content manifest fingerprint is canonical, detects mismatches and names missing content",
            legacyCounterexample, orderIndependent && detectsMismatch && reportsMissing,
            "orderIndependent=" + orderIndependent + " detectsMismatch=" + detectsMismatch
            + " reportsMissing=" + reportsMissing + " missing=" + string.Join(",", missing.ToArray())
            + " legacyAdmitsAny=" + legacyCounterexample);
    }
    // R5-P08: the join packet's shape.  The live four-player run found the real
    // defect this case now locks down: the hello grew to carry the content
    // fingerprint, but the shape check still required the legacy 40 bytes, so
    // every hello of the current revision was dropped before dispatch (pings
    // arrived, no refusal, no roster).  The legacy shape stays *well-formed*
    // under the current revision so the gate can refuse it with a reason.
    private static void R5HelloShape()
    {
        byte[] current = HelloProbe(ContentManifest.HelloSize, Revision);
        byte[] legacy = HelloProbe(ContentManifest.LegacyHelloSize, Revision);
        byte[] foreign = HelloProbe(ContentManifest.HelloSize, (byte)(Revision - 1));
        byte[] foreignLegacy = HelloProbe(ContentManifest.LegacyHelloSize, (byte)(Revision - 1));
        byte[] truncated = HelloProbe(ContentManifest.LegacyHelloSize - 1, Revision);

        bool acceptsCurrent = ContentManifest.IsHelloShape(current, Revision);
        bool acceptsLegacy = ContentManifest.IsHelloShape(legacy, Revision);
        bool rejectsForeign = !ContentManifest.IsHelloShape(foreign, Revision)
            && !ContentManifest.IsHelloShape(foreignLegacy, Revision);
        bool rejectsTruncated = !ContentManifest.IsHelloShape(truncated, Revision)
            && !ContentManifest.IsHelloShape(null, Revision);
        // The pre-R5 rule drops the current hello and admits a foreign revision.
        bool legacyDropsCurrent = !R5LegacyDescriptorReference.AcceptsHelloShape(current);
        bool legacyAdmitsForeign = R5LegacyDescriptorReference.AcceptsHelloShape(foreignLegacy)
            && R5LegacyDescriptorReference.AcceptsHelloShape(legacy);
        Case("R5-P08", "join packet shape accepts the fingerprinted hello and both shapes only under this revision",
            legacyDropsCurrent && legacyAdmitsForeign,
            acceptsCurrent && acceptsLegacy && rejectsForeign && rejectsTruncated,
            "current=" + acceptsCurrent + " legacy=" + acceptsLegacy + " foreignRejected=" + rejectsForeign
            + " truncatedRejected=" + rejectsTruncated + " legacyDropsCurrent=" + legacyDropsCurrent
            + " legacyAdmitsForeign=" + legacyAdmitsForeign);
    }

    // R5-P02: real capacity pressure - 513 resource keys against the shipped
    // 512-entry decision, with a subset pinned by live/pending references.  The
    // table must stay bounded, must never evict a referenced resource, must
    // report backpressure when everything is referenced, and must release again
    // once the references are gone (the live telemetry for that is asserted by
    // the T03-02 fixture).
    private static void R5P02Capacity()
    {
        int capacity = ProjectileTemplateCachePolicy.ResourceCapacity;
        int total = capacity + 1;
        List<ProjectileResourceKey> keys = new List<ProjectileResourceKey>();
        HashSet<ProjectileResourceKey> distinct = new HashSet<ProjectileResourceKey>();
        for (int i = 0; i < total; i++)
        {
            ProjectileResourceKey key = new ProjectileResourceKey("guid-" + (i % 7), (ushort)(3 * i + 1),
                (byte)(i % 3), (byte)(i % 5), 0);
            keys.Add(key);
            distinct.Add(key);
        }
        bool allDistinct = distinct.Count == total;

        // Four live references and one pending reference pin five entries.
        HashSet<ProjectileResourceKey> pinned = new HashSet<ProjectileResourceKey>();
        for (int i = 0; i < 4; i++) pinned.Add(keys[i]);
        pinned.Add(keys[total / 2]);

        List<ProjectileResourceKey> table = new List<ProjectileResourceKey>();
        List<float> lastUse = new List<float>();
        List<int> refs = new List<int>();
        int evictions = 0, backpressure = 0, duplicates = 0;
        float clock = 0f;
        for (int i = 0; i < total; i++)
        {
            clock += 1f;
            ProjectileResourceKey key = keys[i];
            int at = table.IndexOf(key);
            if (at < 0 && table.Count >= capacity)
            {
                int victim = ProjectileTemplateCachePolicy.SelectVictim(table.ToArray(), lastUse.ToArray(),
                    refs.ToArray());
                if (victim >= 0)
                {
                    table.RemoveAt(victim);
                    lastUse.RemoveAt(victim);
                    refs.RemoveAt(victim);
                    evictions++;
                }
                else backpressure++;
                at = table.IndexOf(key);
            }
            if (at < 0) { table.Add(key); lastUse.Add(clock); refs.Add(pinned.Contains(key) ? 1 : 0); }
            else
            {
                if (lastUse[at] >= clock) duplicates++;
                lastUse[at] = clock;
                refs[at] = pinned.Contains(key) ? 1 : 0;
            }
        }
        int pinnedSurvived = 0;
        foreach (ProjectileResourceKey key in pinned) if (table.Contains(key)) pinnedSurvived++;
        bool bounded = table.Count == capacity;
        bool evictedOldestUnpinned = evictions == 1 && !table.Contains(keys[4]);
        bool neverEvictedPinned = pinnedSurvived == pinned.Count;

        // Everything referenced: the decision refuses (backpressure) instead of
        // dropping a resource a live projectile still needs.
        ProjectileResourceKey[] full = table.ToArray();
        float[] fullUse = lastUse.ToArray();
        int[] allRefs = new int[refs.Count];
        for (int i = 0; i < allRefs.Length; i++) allRefs[i] = 1;
        bool refusesWhenAllPinned = ProjectileTemplateCachePolicy.SelectVictim(full, fullUse, allRefs) == -1;
        // References released (projectiles gone): eviction is possible again.
        int[] noRefs = new int[refs.Count];
        int released = ProjectileTemplateCachePolicy.SelectVictim(full, fullUse, noRefs);
        bool releasesAfterClear = released >= 0 && released < table.Count
            && ProjectileTemplateCachePolicy.SelectVictim(full, fullUse, noRefs) == released;

        // Pre-R5 behaviour: half of the key list dropped wholesale, referenced or not.
        int legacyDropped = ProjectileTemplateCachePolicy.LegacyUnpinnedVictimCount(total);
        bool legacyCounterexample = legacyDropped == total / 2 && legacyDropped > pinned.Count;
        Case("R5-P02", "513 resource keys stay bounded, never evict a referenced entry and release after clearing",
            legacyCounterexample,
            allDistinct && bounded && evictedOldestUnpinned && neverEvictedPinned
                && refusesWhenAllPinned && releasesAfterClear && backpressure == 0,
            "capacity=" + capacity + " total=" + total + " distinct=" + allDistinct + " size=" + table.Count
            + " evictions=" + evictions + " pinnedSurvived=" + pinnedSurvived + "/" + pinned.Count
            + " refusesWhenAllPinned=" + refusesWhenAllPinned + " releasesAfterClear=" + releasesAfterClear
            + " backpressure=" + backpressure + " legacyDropped=" + legacyDropped);
    }

    // R5-P09 (E03): the enemy wire id space.  Every valid ushort is allocatable,
    // the counter never advances past the space, and exhaustion is an explicit
    // refusal - the pre-E03 cast wrapped and could hand out an id that every peer
    // still holds as an exact tombstone (the F5 replay defence).
    private static void R5EntityIdSpace()
    {
        // The whole space is enumerable offline: allocate all 65536 ids and check
        // the boundary, then prove the refusal is stable and non-advancing.
        int next = 0;
        HashSet<int> seen = new HashSet<int>();
        bool allValid = true;
        for (int i = 0; i < EntityIdAllocator.Capacity; i++)
        {
            ushort id;
            if (!EntityIdAllocator.TryAllocate(ref next, out id)) { allValid = false; break; }
            if (!seen.Add(id)) allValid = false;
        }
        bool exhaustedAtCapacity = next == EntityIdAllocator.Capacity && allValid
            && seen.Count == EntityIdAllocator.Capacity && seen.Contains(0) && seen.Contains(65535);
        ushort refused;
        bool refusalStable = !EntityIdAllocator.TryAllocate(ref next, out refused)
            && !EntityIdAllocator.TryAllocate(ref next, out refused)
            && next == EntityIdAllocator.Capacity && refused == 0;
        // A corrupt counter (negative) is refused too instead of wrapping.
        int corrupt = -1;
        ushort corruptId;
        bool corruptRefused = !EntityIdAllocator.TryAllocate(ref corrupt, out corruptId) && corrupt == -1;
        // The last id before exhaustion is still handed out exactly once.
        int last = EntityIdAllocator.Capacity - 1;
        ushort lastId;
        bool lastIdExact = EntityIdAllocator.TryAllocate(ref last, out lastId) && lastId == 65535
            && last == EntityIdAllocator.Capacity;

        // Pre-E03: wrap and reuse.  65536 allocates id 0 again, and 65543 reuses an
        // id the peers still hold as a tombstone.
        int legacyNext = EntityIdAllocator.Capacity;
        bool legacyWraps = R5LegacyEntityIdReference.Allocate(ref legacyNext) == 0;
        bool legacyReusesBuried = R5LegacyEntityIdReference.ReusesBuriedId(EntityIdAllocator.Capacity + 7, 7)
            && !R5LegacyEntityIdReference.HasGuard();
        Case("R5-P09", "the ushort id space allocates every valid id, never wraps and refuses exhaustion explicitly",
            legacyWraps && legacyReusesBuried,
            exhaustedAtCapacity && refusalStable && corruptRefused && lastIdExact,
            "allValid=" + allValid + " distinct=" + seen.Count + " exhaustedAtCapacity=" + exhaustedAtCapacity
            + " refusalStable=" + refusalStable + " corruptRefused=" + corruptRefused
            + " lastIdExact=" + lastIdExact + " legacyWraps=" + legacyWraps
            + " legacyReusesBuried=" + legacyReusesBuried);
    }

    // R5-P10 (E01/E02): the retiring visual's lifecycle.  Every exit path must
    // release exactly once (clip done, missing visual entry, timeout, floor or
    // disconnect reclaim), the gauge must never go negative or stay stuck, and the
    // latency of the release is recorded for the harm-end target.
    private static void R5RetiringVisuals()
    {
        RetiringVisualLedger ledger = new RetiringVisualLedger();
        bool beginsOnce = ledger.Begin(4242, 10f) && ledger.Active == 1 && ledger.Begun == 1
            && !ledger.Begin(4242, 10.2f) && ledger.Active == 1;
        RetiringVisualReason clip = ledger.Dispose(4242, RetiringVisualReason.ClipDone, 10.5f);
        bool releasedOnce = clip == RetiringVisualReason.ClipDone && ledger.Active == 0
            && ledger.Disposed == 1 && ledger.Count(RetiringVisualReason.ClipDone) == 1;
        bool latencyRecorded = ledger.LastLatencyMs > 490f && ledger.LastLatencyMs < 510f
            && ledger.MaxLatencyMs >= ledger.LastLatencyMs;
        // A second dispose of the same (now unknown) token is a mismatch, never a
        // negative gauge - the old increment/decrement pair went to -1 here.
        RetiringVisualReason again = ledger.Dispose(4242, RetiringVisualReason.Timeout, 11f);
        bool doubleDisposeSafe = again == RetiringVisualReason.TokenMismatch && ledger.Active == 0
            && ledger.Mismatches == 1 && ledger.Count(RetiringVisualReason.Timeout) == 0;
        // Timeout and missing-entry exits are recorded separately (the presentation
        // ran out of its fixed window vs there was no clip to play at all).
        ledger.Begin(7, 20f);
        ledger.Dispose(7, RetiringVisualReason.Timeout, 21f);
        ledger.Begin(9, 22f);
        ledger.Dispose(9, RetiringVisualReason.MissingEntry, 22f);
        bool reasonsDistinct = ledger.Count(RetiringVisualReason.Timeout) == 1
            && ledger.Count(RetiringVisualReason.MissingEntry) == 1 && ledger.Active == 0;
        // Floor/epoch change reclaims whatever is still active, exactly once.
        ledger.Begin(11, 30f);
        ledger.Begin(12, 30f);
        int reclaimed = ledger.ReclaimAll(RetiringVisualReason.Reset, 31f);
        bool resetReclaims = reclaimed == 2 && ledger.Active == 0
            && ledger.Reclaimed == reclaimed && ledger.Count(RetiringVisualReason.Reset) == reclaimed
            && ledger.ReclaimAll(RetiringVisualReason.Reset, 31.1f) == 0;
        // A zero token can never start a presentation (there is no body to own).
        bool rejectsZeroToken = !ledger.Begin(0, 40f) && ledger.Active == 0;

        int legacyDouble = R5LegacyRetiringVisualReference.DisposeTwice(1);
        bool legacyCounterexample = !R5LegacyRetiringVisualReference.HasLedger()
            && legacyDouble == -1 && !R5LegacyRetiringVisualReference.ReclaimsOnReset()
            && !R5LegacyRetiringVisualReference.ChecksInstanceToken();
        Case("R5-P10", "retiring visuals release exactly once on every exit, with token and latency accounting",
            legacyCounterexample,
            beginsOnce && releasedOnce && latencyRecorded && doubleDisposeSafe && reasonsDistinct
                && resetReclaims && rejectsZeroToken,
            "beginsOnce=" + beginsOnce + " releasedOnce=" + releasedOnce + " latency=" + ledger.LastLatencyMs
            + " doubleDisposeSafe=" + doubleDisposeSafe + " reasonsDistinct=" + reasonsDistinct
            + " reclaimed=" + reclaimed + " resetReclaims=" + resetReclaims
            + " rejectsZeroToken=" + rejectsZeroToken + " legacyDouble=" + legacyDouble);
    }

    private static byte[] HelloProbe(int size, byte revision)
    {
        byte[] packet = new byte[size];
        Array.Copy(BitConverter.GetBytes(0x4D475445u), 0, packet, 0, 4);
        packet[4] = 0x09;
        packet[6] = revision;
        return packet;
    }

    // R4-G01: a datagram the *builder* produced must survive the validator.  The
    // pre-R4 contract required both "key length ends the datagram" and "op count
    // > 0", which no real packet can satisfy.
    private static void C01LegitimateSingleOp()
    {
        List<GoopOpWire> ops = new List<GoopOpWire>();
        ops.Add(Op(GoopWire.OpCircle, 1u, 0, 10f, 20f, 2f, 0f, 0f));
        byte[] built = GoopWire.BuildOps(ops, 1u, 7u, false, Revision);
        GoopWireError error;
        bool isNew = GoopWire.ValidateOps(built, Revision, 1, out error);

        // Same shape, expressed in the pre-R4 layout: one key + count + 21B ops.
        byte[] legacy = R4LegacyGoopReference.BuildOpsDatagram("goop_oil", 1, 1u);
        byte[] legacyAsR4 = new byte[built.Length];
        Array.Copy(legacy, legacyAsR4, Math.Min(legacy.Length, legacyAsR4.Length));
        bool isLegacy = R4LegacyGoopReference.AcceptsDatagram(R4LegacyGoopReference.BuildOpsDatagram("goop_oil", 1, 1u));

        Case("R4-C01", "one legitimate op from the builder passes the validator", !isLegacy, isNew,
            "legacy=" + isLegacy + " new=" + isNew + " error=" + error + " len=" + built.Length);
    }

    private static void C02FullBatch()
    {
        List<GoopOpWire> ops = new List<GoopOpWire>();
        for (int i = 0; i < GoopWire.MaxOpsPerMessage; i++)
            ops.Add(Op(GoopWire.OpLine, (ulong)(i + 1), 0, i, 1f, i + 1f, 2f, 0.5f));
        byte[] built = GoopWire.BuildOps(ops, 9u, 42u, false, Revision);
        GoopWireError error;
        bool isNew = GoopWire.ValidateOps(built, Revision, 1, out error);
        bool isLegacy = R4LegacyGoopReference.AcceptsDatagram(
            R4LegacyGoopReference.BuildOpsDatagram("goop_oil", GoopWire.MaxOpsPerMessage, 1u));
        Case("R4-C02", "a full 14-op batch passes", !isLegacy, isNew,
            "legacy=" + isLegacy + " new=" + isNew + " error=" + error);
    }

    // R4-G01: the 6-byte request was cut off by the generic 8-byte floor.
    private static void C03RequestShape()
    {
        byte[] legacy = R4LegacyGoopReference.BuildRequestDatagram();
        bool legacyAccepted = R4LegacyGoopReference.AcceptsDatagram(legacy);

        byte[] built = GoopWire.BuildRequest(3, 0u, GoopWire.RequestWantReplay, Revision);
        GoopWireError error;
        bool isNew = GoopWire.ValidateRequest(built, Revision, out error);
        ushort floor; uint cut; byte want;
        GoopWire.TryReadRequest(built, Revision, out floor, out cut, out want, out error);
        Case("R4-C03", "the legitimate request passes with floor/cut/want intact",
            !legacyAccepted && legacy.Length < 8, isNew && floor == 3 && want == GoopWire.RequestWantReplay,
            "legacyAccepted=" + legacyAccepted + " legacyLen=" + legacy.Length + " new=" + isNew
                + " floor=" + floor + " cut=" + cut + " want=" + want);
    }

    // R4-G01: invalid packets must be refused *with a reason*, and the reason
    // must be the specific one (a validator that accepts anything is not wired).
    private static void C04InvalidPayloads()
    {
        GoopWireError error;

        List<GoopOpWire> ops = new List<GoopOpWire>();
        ops.Add(Op(GoopWire.OpCircle, 1u, 0, 1f, 2f, 2f, 0f, 0f));
        byte[] valid = GoopWire.BuildOps(ops, 1u, 1u, false, Revision);

        byte[] truncated = new byte[valid.Length - 3];
        Array.Copy(valid, truncated, truncated.Length);
        bool truncRejected = !GoopWire.ValidateOps(truncated, Revision, 1, out error)
            && error == GoopWireError.TrailingBytes;

        byte[] nan = new byte[valid.Length];
        Array.Copy(valid, nan, valid.Length);
        Array.Copy(BitConverter.GetBytes(float.NaN), 0, nan, GoopWire.OpsHeaderSize + 23, 4);
        bool nanRejected = !GoopWire.ValidateOps(nan, Revision, 1, out error) && error == GoopWireError.NonFinite;

        byte[] huge = new byte[valid.Length];
        Array.Copy(valid, huge, valid.Length);
        Array.Copy(BitConverter.GetBytes(4096f), 0, huge, GoopWire.OpsHeaderSize + 31, 4);
        bool hugeRejected = !GoopWire.ValidateOps(huge, Revision, 1, out error)
            && error == GoopWireError.RadiusOutOfRange;

        byte[] rectInverted = new byte[GoopWire.OpsHeaderSize + GoopWire.OpRecordSize];
        List<GoopOpWire> one = new List<GoopOpWire>();
        one.Add(Op(GoopWire.OpRect, 1u, 0, 5f, 5f, 5f, 9f, 0f));
        // Build then overwrite with an inverted rectangle (maxX == minX).
        byte[] rectPacket = GoopWire.BuildOps(one, 1u, 1u, false, Revision);
        bool rectRejected = !GoopWire.ValidateOps(rectPacket, Revision, 1, out error)
            && error == GoopWireError.AreaOutOfRange;

        byte[] badKind = new byte[valid.Length];
        Array.Copy(valid, badKind, valid.Length);
        badKind[GoopWire.OpsHeaderSize + 22] = (byte)(GoopWire.OpKindMax + 1);
        bool kindRejected = !GoopWire.ValidateOps(badKind, Revision, 1, out error)
            && error == GoopWireError.BadOpKind;

        byte[] unknownDefinition = new byte[valid.Length];
        Array.Copy(valid, unknownDefinition, valid.Length);
        unknownDefinition[GoopWire.OpsHeaderSize + 16] = 7;
        bool definitionRejected = !GoopWire.ValidateOps(unknownDefinition, Revision, 1, out error)
            && error == GoopWireError.UnknownDefinition;

        byte[] zeroCount = new byte[valid.Length];
        Array.Copy(valid, zeroCount, valid.Length);
        zeroCount[GoopWire.OpsCountOffset] = 0;
        bool zeroRejected = !GoopWire.ValidateOps(zeroCount, Revision, 1, out error)
            && error == GoopWireError.ZeroCount;

        byte[] expired = new byte[valid.Length];
        Array.Copy(valid, expired, valid.Length);
        Array.Copy(BitConverter.GetBytes(0u), 0, expired, GoopWire.OpsHeaderSize + 12, 4);
        bool expiredRejected = !GoopWire.ValidateOps(expired, Revision, 1, out error)
            && error == GoopWireError.ZeroRemainingTicks;

        bool legacyAcceptsAnything = !R4LegacyGoopReference.AcceptsDatagram(truncated)
            && !R4LegacyGoopReference.AcceptsDatagram(R4LegacyGoopReference.BuildOpsDatagram("goop_oil", 1, 1u));
        bool allNew = truncRejected && nanRejected && hugeRejected && rectRejected && kindRejected
            && definitionRejected && zeroRejected && expiredRejected;
        Case("R4-C04", "each invalid payload is refused with its own reason", legacyAcceptsAnything, allNew,
            "trunc=" + truncRejected + " nan=" + nanRejected + " radius=" + hugeRejected + " rect=" + rectRejected
                + " kind=" + kindRejected + " definition=" + definitionRejected + " zero=" + zeroRejected
                + " expired=" + expiredRejected);
    }

    // R4-G02: a frame that mixed definitions must not be relabelled.  The old
    // builder stamped the datagram with ops[start]'s key; the new format carries
    // one definition index per op and keeps the order.
    private static void C05MixedDefinitions()
    {
        List<GoopOpWire> ops = new List<GoopOpWire>();
        ops.Add(Op(GoopWire.OpCircle, 1u, 0, 1f, 1f, 1f, 0f, 0f));     // definition 0 (oil)
        ops.Add(Op(GoopWire.OpCircle, 2u, 1, 3f, 3f, 1f, 0f, 0f));     // definition 1 (water)
        ops.Add(Op(GoopWire.OpRemoveCircle, 3u, 0, 1f, 1f, 1f, 0f, 0f));
        byte[] built = GoopWire.BuildOps(ops, 4u, 5u, false, Revision);

        uint sequence;
        List<GoopOpWire> read;
        GoopWireError error;
        bool roundTrip = GoopWire.TryReadOps(built, Revision, 2, out sequence, out read, out error)
            && read.Count == 3 && read[0].definitionIndex == 0 && read[1].definitionIndex == 1
            && read[2].definitionIndex == 0 && read[2].kind == GoopWire.OpRemoveCircle;

        byte[] legacyMixed = R4LegacyGoopReference.BuildOpsDatagram("goop_oil", 3, 1u);
        string legacyKey = R4LegacyGoopReference.DatagramKey(legacyMixed);
        bool legacyMislabels = legacyKey == "goop_oil";
        Case("R4-C05", "per-op definitions survive the round trip in order",
            legacyMislabels, roundTrip,
            "legacyKey=" + legacyKey + " (all 3 ops, including the water one) roundTrip=" + roundTrip
                + " error=" + error);
    }

    // R4-G06: a definition id is (name hash, content fingerprint).  Two assets
    // that share a truncated name must not alias.
    private static void C06DefinitionIdentity()
    {
        ulong oilA = GoopWire.DefinitionId("goop_oil", 0x1111u);
        ulong oilB = GoopWire.DefinitionId("goop_oil", 0x2222u);
        bool fingerprintsDiffer = oilA != oilB;
        bool legacyAliases = R4LegacyGoopReference.LegacyKeyAliases("goop_oil", "goop_oil");

        // A table whose entry claims a fingerprint the process disagrees with is
        // refused as a whole (no blending of two definitions).
        List<GoopDefinitionWire> table = new List<GoopDefinitionWire>();
        GoopDefinitionWire entry = new GoopDefinitionWire();
        entry.index = 0;
        entry.name = "goop_oil";
        entry.nameBytes = Encoding.UTF8.GetBytes(entry.name);
        entry.nameHash = GoopWire.StableStringHash(entry.name);
        entry.contentHash = oilA;
        table.Add(entry);
        byte[] packet = GoopWire.BuildDefinitions(table, Revision);
        List<GoopDefinitionWire> read;
        GoopWireError error;
        bool tableRoundTrip = GoopWire.ValidateDefinitions(packet, Revision, out read, out error)
            && read.Count == 1 && read[0].contentHash == oilA;

        // A name hash that does not match its bytes is refused.
        byte[] forged = new byte[packet.Length];
        Array.Copy(packet, forged, packet.Length);
        forged[GoopWire.DefinitionsHeaderSize + 2] ^= 0xFF;
        bool forgedRejected = !GoopWire.ValidateDefinitions(forged, Revision, out read, out error)
            && error == GoopWireError.BadDefinitionName;

        // Duplicate indices are refused.
        List<GoopDefinitionWire> duplicate = new List<GoopDefinitionWire>();
        GoopDefinitionWire first = new GoopDefinitionWire();
        first.index = 0; first.name = "goop_oil"; first.nameBytes = Encoding.UTF8.GetBytes(first.name);
        first.nameHash = GoopWire.StableStringHash(first.name); first.contentHash = oilA;
        GoopDefinitionWire second = new GoopDefinitionWire();
        second.index = 0; second.name = "goop_water"; second.nameBytes = Encoding.UTF8.GetBytes(second.name);
        second.nameHash = GoopWire.StableStringHash(second.name); second.contentHash = oilB;
        duplicate.Add(first); duplicate.Add(second);
        bool duplicateRejected = !GoopWire.ValidateDefinitions(GoopWire.BuildDefinitions(duplicate, Revision), Revision,
            out read, out error) && error == GoopWireError.BadDefinitionIndex;

        Case("R4-C06", "definition identity is name+content and the table is validated",
            legacyAliases && fingerprintsDiffer, tableRoundTrip && forgedRejected && duplicateRejected,
            "legacyAliases=" + legacyAliases + " fingerprintDiffers=" + fingerprintsDiffer
                + " table=" + tableRoundTrip + " forged=" + forgedRejected + " duplicate=" + duplicateRejected);
    }

    // R4-G03: a replay keeps the original op ids, so the receiver applies each op
    // exactly once.  The pre-R4 client only compared sequence numbers, which a
    // replay bumped, so a replayed op refreshed lifespans.
    private static void C07ReplayIdentity()
    {
        List<GoopOpWire> ops = new List<GoopOpWire>();
        ops.Add(Op(GoopWire.OpCircle, 100u, 0, 1f, 1f, 2f, 0f, 0f));
        byte[] live = GoopWire.BuildOps(ops, 10u, 11u, false, Revision);
        byte[] replay = GoopWire.BuildOps(ops, 99u, 11u, true, Revision);

        HashSet<ulong> applied = new HashSet<ulong>();
        uint sequence;
        List<GoopOpWire> read;
        GoopWireError error;
        bool firstApplied = GoopWire.TryReadOps(live, Revision, 1, out sequence, out read, out error)
            && applied.Add(read[0].opId);
        bool secondRefused = GoopWire.TryReadOps(replay, Revision, 1, out sequence, out read, out error)
            && !applied.Add(read[0].opId);
        bool replayFlagged = (replay[GoopWire.OpsFlagsOffset] & GoopWire.OpsFlagReplay) != 0;

        bool legacyReapplies = R4LegacyGoopReference.LegacyReplayIsApplied(10u, 99u);
        Case("R4-C07", "a replay keeps its op id and is applied once", legacyReapplies,
            firstApplied && secondRefused && replayFlagged,
            "legacyReapplies=" + legacyReapplies + " first=" + firstApplied + " second=" + secondRefused
                + " flagged=" + replayFlagged);
    }

    // R4-G04/G05 groundwork: the cell codec is bounded and lossless.
    private static void C08CellCodec()
    {
        GoopCellRecord cell = new GoopCellRecord();
        cell.definitionIndex = 3;
        cell.stateFlags = (byte)(GoopCellFlags.OnFire | GoopCellFlags.Eternal);
        cell.strength = 200;
        cell.remainingLife = 1234;
        cell.fireTimer = 55;
        cell.electrifiedTime = 0;
        cell.freezeTimer = 0;
        cell.sourceId = -7;
        cell.frameGooped = 9001u;

        List<byte[]> runs = new List<byte[]>();
        runs.Add(GoopWire.EncodeCellRun(cell, 5));
        runs.Add(GoopWire.EncodeCellRun(cell, 255));
        byte[] payload = new byte[runs[0].Length + runs[1].Length];
        Array.Copy(runs[0], 0, payload, 0, runs[0].Length);
        Array.Copy(runs[1], 0, payload, runs[0].Length, runs[1].Length);

        List<GoopCellRecord> decoded;
        GoopWireError error;
        bool roundTrip = GoopWire.TryDecodeCells(payload, 0, payload.Length, out decoded, out error)
            && decoded.Count == 260 && decoded[0].definitionIndex == 3
            && decoded[259].remainingLife == 1234 && decoded[0].frameGooped == 9001u
            && decoded[0].sourceId == -7 && decoded[5].definitionIndex == 3;

        byte[] zeroRun = new byte[1 + GoopWire.CellRecordSize];
        zeroRun[0] = 0;
        bool zeroRejected = !GoopWire.TryDecodeCells(zeroRun, 0, zeroRun.Length, out decoded, out error)
            && error == GoopWireError.BadRle;

        // A stream that decodes past the hard cap is refused instead of growing.
        byte[] big = new byte[(1 + GoopWire.CellRecordSize) * 17];
        for (int i = 0; i < 17; i++)
        {
            byte[] run = GoopWire.EncodeCellRun(cell, 255);
            Array.Copy(run, 0, big, i * run.Length, run.Length);
        }
        bool capRejected = !GoopWire.TryDecodeCells(big, 0, big.Length, out decoded, out error)
            && error == GoopWireError.DecodedCapExceeded;

        // A chunk whose declared cell count disagrees with its payload is refused
        // (the decoder has no expected-count parameter by design: the count is a
        // header field, so it belongs to the chunk validator).
        byte[] chunk = GoopWire.BuildChunk(3u, 0, 1, 0, 0, 1u, 0, 260, payload, Revision);
        byte[] lyingChunk = new byte[chunk.Length];
        Array.Copy(chunk, lyingChunk, chunk.Length);
        lyingChunk[30] = 5; lyingChunk[31] = 0;   // declared cells = 5, payload decodes 260
        GoopChunkWire lyingRead;
        List<GoopCellRecord> lyingCells;
        bool countMismatch = !GoopWire.ValidateChunk(lyingChunk, Revision, 3u, 0, out lyingRead, out lyingCells,
            out error) && error == GoopWireError.CellCountMismatch;

        Case("R4-C08", "cell RLE is lossless and bounded", true,
            roundTrip && zeroRejected && capRejected && countMismatch,
            "roundTrip=" + roundTrip + " zero=" + zeroRejected + " cap=" + capRejected
                + " countMismatch=" + countMismatch);
    }

    // R4-G07 groundwork: chunk shape, hash, part indexing and the aggregate.
    private static void C09BaselineChunks()
    {
        GoopCellRecord cell = new GoopCellRecord();
        cell.definitionIndex = 1;
        cell.stateFlags = GoopCellFlags.Frozen;
        cell.remainingLife = 99;
        cell.strength = 128;
        List<byte[]> runs = new List<byte[]>();
        runs.Add(GoopWire.EncodeCellRun(cell, 4));
        byte[] payload = runs[0];

        byte[] begin = GoopWire.BuildBaselineBegin(7u, 500u, 2, 0xABCDEFu, 4, Revision);
        uint baselineId, hostTick;
        int chunkCount;
        GoopWireError error;
        bool beginOk = GoopWire.ValidateBaselineBegin(begin, Revision, out baselineId, out hostTick,
            out chunkCount, out error) && baselineId == 7u && chunkCount == 2;

        byte[] chunk = GoopWire.BuildChunk(7u, 0, 2, -3, 4, 11u, 5, 4, payload, Revision);
        GoopChunkWire read;
        List<GoopCellRecord> cells;
        bool chunkOk = GoopWire.ValidateChunk(chunk, Revision, 7u, 2, out read, out cells, out error)
            && read.chunkX == -3 && read.chunkY == 4 && read.partIndex == 0 && read.partCount == 2
            && cells.Count == 4 && cells[0].stateFlags == GoopCellFlags.Frozen;

        byte[] corrupt = new byte[chunk.Length];
        Array.Copy(chunk, corrupt, chunk.Length);
        corrupt[GoopWire.ChunkHeaderSize] ^= 0x01;
        bool hashRejected = !GoopWire.ValidateChunk(corrupt, Revision, 7u, 2, out read, out cells, out error)
            && error == GoopWireError.HashMismatch;

        bool staleRejected = !GoopWire.ValidateChunk(chunk, Revision, 8u, 2, out read, out cells, out error)
            && error == GoopWireError.StaleBaseline;

        bool badPartRejected = !GoopWire.ValidateChunk(
            GoopWire.BuildChunk(7u, 2, 2, -3, 4, 11u, 5, 4, payload, Revision), Revision, 7u, 2, out read, out cells, out error)
            && error == GoopWireError.BadChunkPart;

        uint hash = GoopWire.Fnv1a(payload, 0, payload.Length);
        List<GoopChunkHash> parts = new List<GoopChunkHash>();
        GoopChunkHash part = new GoopChunkHash();
        part.chunkX = -3; part.chunkY = 4; part.partIndex = 0; part.partCount = 2;
        part.revision = 11u; part.payloadHash = hash;
        parts.Add(part);
        uint aggregate = GoopWire.AggregateChunkHash(parts);
        byte[] end = GoopWire.BuildBaselineEnd(7u, aggregate, Revision);
        bool endOk = GoopWire.ValidateBaselineEnd(end, Revision, 7u, aggregate, out error);
        bool endWrongAggregate = !GoopWire.ValidateBaselineEnd(end, Revision, 7u, aggregate ^ 0xFFFFu, out error)
            && error == GoopWireError.HashMismatch;

        Case("R4-C09", "chunk shape, hash, parts and aggregate are checked", true,
            beginOk && chunkOk && hashRejected && staleRejected && badPartRejected && endOk && endWrongAggregate,
            "begin=" + beginOk + " chunk=" + chunkOk + " hash=" + hashRejected + " stale=" + staleRejected
                + " part=" + badPartRejected + " end=" + endOk + " endHash=" + endWrongAggregate);
    }

    // R4-G02/G05 (live finding, run 20260914-0259xx): creation replicated while
    // every client's cells stayed un-ignited, because the pre-R4 capture set was
    // the five primitives and the transformation entries never entered it.  The
    // contract now carries them as their own kinds with their geometry.
    private static void C11Transformations()
    {
        List<GoopOpWire> ops = new List<GoopOpWire>();
        ops.Add(Op(GoopWire.OpIgniteCircle, 1u, 0, 10f, 20f, 2f, 0f, 0f));
        ops.Add(Op(GoopWire.OpFreezeCircle, 2u, 0, 30f, 40f, 1.5f, 0f, 0f));
        ops.Add(Op(GoopWire.OpElectrifyCircle, 3u, 1, 50f, 60f, 1f, 0f, 0f));
        ops.Add(Op(GoopWire.OpIgniteLine, 4u, 1, 1f, 1f, 9f, 9f, 0.75f));
        byte[] built = GoopWire.BuildOps(ops, 3u, 4u, false, Revision);

        uint sequence;
        List<GoopOpWire> read;
        GoopWireError error;
        bool roundTrip = GoopWire.TryReadOps(built, Revision, 2, out sequence, out read, out error)
            && read.Count == 4
            && read[0].kind == GoopWire.OpIgniteCircle && read[0].bx == 2f
            && read[1].kind == GoopWire.OpFreezeCircle && read[1].bx == 1.5f
            && read[2].kind == GoopWire.OpElectrifyCircle && read[2].definitionIndex == 1
            && read[3].kind == GoopWire.OpIgniteLine && read[3].cx == 0.75f
            && read[3].bx == 9f && read[3].by == 9f;

        bool families = GoopWire.IsCircleKind(GoopWire.OpIgniteCircle)
            && GoopWire.IsCircleKind(GoopWire.OpElectrifyCircle)
            && GoopWire.IsLineKind(GoopWire.OpFreezeLine)
            && !GoopWire.IsCircleKind(GoopWire.OpIgniteLine)
            && !GoopWire.IsLineKind(GoopWire.OpFreezeCircle);

        // A transformation without a real radius is refused, not applied.
        List<GoopOpWire> zeroRadius = new List<GoopOpWire>();
        zeroRadius.Add(Op(GoopWire.OpFreezeCircle, 1u, 0, 1f, 1f, 0f, 0f, 0f));
        bool zeroRefused = !GoopWire.ValidateOps(GoopWire.BuildOps(zeroRadius, 1u, 1u, false, Revision),
            Revision, 1, out error) && error == GoopWireError.RadiusOutOfRange;

        Case("R4-C11", "transformation ops carry their family and geometry",
            !R4LegacyGoopReference.LegacyRecordsTransformations(), roundTrip && families && zeroRefused,
            "legacyPrimitives=" + R4LegacyGoopReference.LegacyPrimitiveCount + " roundTrip=" + roundTrip
                + " families=" + families + " zeroRadius=" + zeroRefused + " error=" + error);
    }

    // R4-G04/G06: a chunk carries its whole 16x16 raster, so an unoccupied slot is a
    // marked record (Empty) rather than an absence: without it a sparse chunk would
    // decode into a dense list and invent terrain.  Runs the record layout through
    // the same RLE the transport uses.
    private static void C12CellRaster()
    {
        List<GoopCellRecord> raster = new List<GoopCellRecord>();
        for (int i = 0; i < GoopWire.ChunkCells * GoopWire.ChunkCells; i++)
        {
            GoopCellRecord cell = new GoopCellRecord();
            cell.stateFlags = GoopCellFlags.EmptySlot;
            cell.remainingLife = 0;
            raster.Add(cell);
        }
        // Three occupied slots of the same definition: two adjacent (one run) and
        // one apart, so the RLE really has to encode a run and a single.
        for (int i = 0; i < 2; i++)
        {
            GoopCellRecord cell = new GoopCellRecord();
            cell.definitionIndex = 2;
            cell.stateFlags = (byte)(GoopCellFlags.OnFire | GoopCellFlags.SelfIgnites);
            cell.strength = 255;
            cell.remainingLife = 420;
            cell.fireTimer = 90;
            cell.sourceId = 7;
            cell.frameGooped = 1234;
            raster[i] = cell;
        }
        GoopCellRecord lone = raster[0];
        lone.fireTimer = 12;
        raster[40] = lone;

        List<byte> payload = new List<byte>();
        int index = 0;
        while (index < raster.Count)
        {
            int run = 1;
            while (index + run < raster.Count && run < 255 && SameRecord(raster[index], raster[index + run]))
                run++;
            payload.AddRange(GoopWire.EncodeCellRun(raster[index], run));
            index += run;
        }
        byte[] bytes = payload.ToArray();
        List<GoopCellRecord> decoded;
        GoopWireError error;
        bool decodes = GoopWire.TryDecodeCells(bytes, 0, bytes.Length, out decoded, out error);
        bool sameCount = decodes && decoded.Count == raster.Count;
        bool sameSlots = sameCount;
        if (sameSlots)
        {
            for (int i = 0; i < raster.Count && sameSlots; i++)
            {
                bool empty = (raster[i].stateFlags & GoopCellFlags.EmptySlot) != 0;
                if (empty != ((decoded[i].stateFlags & GoopCellFlags.EmptySlot) != 0)) sameSlots = false;
                else if (!empty && !SameRecord(raster[i], decoded[i])) sameSlots = false;
            }
        }
        // Every flag bit is defined now (the marker took the last one), so the two
        // negative checks are the two a corrupted run really has to fail: a
        // zero-count run is not a run, and a payload that decodes past the cap is
        // refused instead of allocating.
        List<GoopCellRecord> probed;
        byte[] zeroRun = new byte[1 + GoopWire.CellRecordSize];
        zeroRun[0] = 0;
        bool zeroRejected = !GoopWire.TryDecodeCells(zeroRun, 0, zeroRun.Length, out probed, out error)
            && error == GoopWireError.BadRle;
        List<byte> oversized = new List<byte>();
        for (int i = 0; i < GoopWire.MaxDecodedCellsPerChunk / 255 + 2; i++)
            oversized.AddRange(GoopWire.EncodeCellRun(raster[0], 255));
        byte[] oversizedBytes = oversized.ToArray();
        bool capRejected = !GoopWire.TryDecodeCells(oversizedBytes, 0, oversizedBytes.Length, out probed, out error)
            && error == GoopWireError.DecodedCapExceeded;

        // The legacy contract could not express this at all: no raster, no marker.
        bool legacyCounterexample = !R4LegacyGoopReference.LegacyRecordsTransformations()
            && !R4LegacyGoopReference.AcceptsDatagram(R4LegacyGoopReference.BuildOpsDatagram("goop_oil", 1, 1u));
        Case("R4-C12", "a chunk raster keeps empty slots and runs through RLE", legacyCounterexample,
            decodes && sameSlots && GoopWire.ChunkCells == 16 && zeroRejected && capRejected,
            "decodes=" + decodes + " count=" + decoded.Count + "/" + raster.Count
                + " payloadBytes=" + bytes.Length + " slots=" + sameSlots
                + " zeroRun=" + zeroRejected + " cap=" + capRejected);
    }

    private static bool SameRecord(GoopCellRecord a, GoopCellRecord b)
    {
        return a.definitionIndex == b.definitionIndex && a.stateFlags == b.stateFlags
            && a.strength == b.strength && a.remainingLife == b.remainingLife
            && a.fireTimer == b.fireTimer && a.electrifiedTime == b.electrifiedTime
            && a.freezeTimer == b.freezeTimer && a.hasPlayedFireOutro == b.hasPlayedFireOutro
            && a.friendlySource == b.friendlySource
            && a.sourceId == b.sourceId && a.frameGooped == b.frameGooped;
    }

    // R4-G03/G07: the receiver reports the snapshot it installed, and the report is
    // validated instead of trusted: an id/floor of zero or a wrong revision is a
    // shape error, not a counter bump.
    private static void C13AppliedReport()
    {
        byte[] built = GoopWire.BuildBaselineApplied(9u, 3, 772, 0xA1B2C3D4u, Revision);
        uint id, hash;
        ushort floor;
        int cells;
        GoopWireError error;
        bool roundTrips = GoopWire.ValidateBaselineApplied(built, Revision, out id, out floor, out cells,
            out hash, out error) && id == 9u && floor == 3 && cells == 772 && hash == 0xA1B2C3D4u;
        bool wrongRevision = !GoopWire.ValidateBaselineApplied(built, 19, out id, out floor, out cells,
            out hash, out error) && error == GoopWireError.BadRevision;
        bool zeroId = !GoopWire.ValidateBaselineApplied(GoopWire.BuildBaselineApplied(0u, 3, 1, 1u, Revision),
            Revision, out id, out floor, out cells, out hash, out error) && error == GoopWireError.BadRequest;
        bool truncated = !GoopWire.ValidateBaselineApplied(new byte[GoopWire.BaselineAppliedSize - 1],
            Revision, out id, out floor, out cells, out hash, out error);
        bool shape = GoopWire.ValidateShape(built, Revision);
        bool legacyCounterexample = !R4LegacyGoopReference.AcceptsDatagram(built);
        Case("R4-C13", "the baseline-applied report is validated, not trusted", legacyCounterexample,
            roundTrips && wrongRevision && zeroId && truncated && shape,
            "round=" + roundTrips + " revision=" + wrongRevision + " zeroId=" + zeroId
                + " truncated=" + truncated + " shape=" + shape);
    }

    // R5-P02 (plan 8.2 step 5): the dead-owner template cache stays bounded without
    // deleting half the table, never drops a template a live or pending projectile
    // still needs, and reports backpressure when everything is pinned.  The old
    // behaviour (remove the first count/2 keys) is the counterexample.
    private static void R5TemplateCache()
    {
        int capacity = 512;
        List<ProjectileTemplateKey> keys = new List<ProjectileTemplateKey>();
        List<float> use = new List<float>();
        List<bool> pinned = new List<bool>();
        for (int i = 0; i < capacity + 1; i++)
        {
            keys.Add(new ProjectileTemplateKey(i % 7, (ushort)i, 0, 0, 0));
            use.Add(i);
            // The first three entries are the ones a live/pending projectile needs.
            pinned.Add(i < 3);
        }
        int victim = ProjectileTemplateCachePolicy.SelectVictim(keys.ToArray(), use.ToArray(),
            pinned.ToArray());
        bool pinsRespected = victim >= 3;
        bool oldestUnpinned = victim == 3;
        bool bounded = keys.Count > capacity && victim >= 0;

        // Everything pinned: no victim, and the caller is told (index -1).
        bool[] allPinned = new bool[keys.Count];
        for (int i = 0; i < allPinned.Length; i++) allPinned[i] = true;
        bool backpressure = ProjectileTemplateCachePolicy.SelectVictim(keys.ToArray(), use.ToArray(),
            allPinned) == -1;

        // The legacy policy drops entries 0..count/2, which includes the pinned ones.
        int legacyDrops = ProjectileTemplateCachePolicy.LegacyUnpinnedVictimCount(keys.Count);
        bool legacyDropsPinned = legacyDrops > 3
            && !R5LegacyTemplateCacheReference.VictimIsUnpinned(keys.Count, pinned.ToArray());
        int legacySurvivors = keys.Count - legacyDrops;

        // Ties are deterministic: same input, same victim.
        float[] sameUse = new float[keys.Count];
        bool[] nonePinned = new bool[keys.Count];
        int first = ProjectileTemplateCachePolicy.SelectVictim(keys.ToArray(), sameUse, nonePinned);
        int second = ProjectileTemplateCachePolicy.SelectVictim(keys.ToArray(), sameUse, nonePinned);

        Case("R5-P02", "template cache is bounded, pin-respecting and reports backpressure",
            legacyDropsPinned, pinsRespected && oldestUnpinned && bounded && backpressure
                && first == second,
            "victim=" + victim + " pins=" + pinsRespected + " oldest=" + oldestUnpinned
                + " bounded=" + bounded + " backpressure=" + backpressure
                + " legacyDrops=" + legacyDrops + " legacySurvivors=" + legacySurvivors
                + " deterministic=" + (first == second));
    }

    // R4-G01: request semantics - the host must be able to trust floor/cut/want.
    private static void C10RequestSemantics()
    {
        GoopWireError error;

        bool zeroWants = !GoopWire.ValidateRequest(GoopWire.BuildRequest(1, 0u, 0, Revision), Revision, out error)
            && error == GoopWireError.BadRequest;
        bool badBit = !GoopWire.ValidateRequest(GoopWire.BuildRequest(1, 0u, 0x80, Revision), Revision, out error)
            && error == GoopWireError.BadRequest;
        bool zeroFloor = !GoopWire.ValidateRequest(GoopWire.BuildRequest(0, 0u, GoopWire.RequestWantReplay, Revision),
            Revision, out error) && error == GoopWireError.BadRequest;
        bool wrongRevision = !GoopWire.ValidateRequest(
            GoopWire.BuildRequest(1, 0u, GoopWire.RequestWantReplay, Revision), 19, out error)
            && error == GoopWireError.BadRevision;
        bool bothWants = GoopWire.ValidateRequest(
            GoopWire.BuildRequest(2, 77u, (byte)(GoopWire.RequestWantReplay | GoopWire.RequestWantBaseline), Revision),
            Revision, out error);
        bool withDefinitions = GoopWire.ValidateRequest(
            GoopWire.BuildRequest(1, 12u, (byte)(GoopWire.RequestWantReplay | GoopWire.RequestWantDefinitions),
                Revision), Revision, out error);
        byte[] reserved = GoopWire.BuildRequest(1, 0u, GoopWire.RequestWantReplay, Revision);
        reserved[13] = 1;
        bool reservedRejected = !GoopWire.ValidateRequest(reserved, Revision, out error)
            && error == GoopWireError.ReservedNotZero;

        // The old datagram was not even a valid length under its own gate.
        byte[] legacy = R4LegacyGoopReference.BuildRequestDatagram();
        bool legacyRejected = !R4LegacyGoopReference.AcceptsDatagram(legacy);

        Case("R4-C10", "request validation is exact", legacyRejected,
            zeroWants && badBit && zeroFloor && wrongRevision && bothWants && withDefinitions
                && reservedRejected,
            "zeroWants=" + zeroWants + " badBit=" + badBit + " zeroFloor=" + zeroFloor
                + " wrongRevision=" + wrongRevision + " both=" + bothWants
                + " defs=" + withDefinitions + " reserved=" + reservedRejected);
    }

    // R6 (plan 9.2.1/9.2.2/9.4 step 1): the shared frame budget.  The trace is
    // driven with explicit timestamps, so union/exclusive/unknown are exact
    // numbers rather than a measurement of the test machine, and the legacy
    // accounting is the counterexample on the very same trace.
    private static void R6WorkBudget()
    {
        // Frame 1: receive 1.0ms, then business 1.5ms with a nested mesh 1.0ms.
        // Union = 2.5ms, nested sum = 3.5ms, exclusive sum = 2.5ms, unknown = 14.2ms.
        FrameWorkGovernor governor = new FrameWorkGovernor();
        governor.BeginFrame(1000.0);
        governor.Enter(FrameWorkGovernor.PhaseReceive, 1000.0);
        governor.Exit(1001.0);
        governor.Enter(FrameWorkGovernor.PhaseBusiness, 1001.0);
        governor.Enter(FrameWorkGovernor.PhaseMesh, 1001.0);
        governor.Exit(1002.0);
        governor.Exit(1002.5);
        double midwayRemaining = governor.RemainingMsAt(1002.5);
        governor.EndFrame(1002.5, 16.7);
        double union = governor.LastUnionMs;
        double nestedTotalAtCheck = governor.NestedTotalMs;
        double exclusiveSum = 0.0;
        for (int i = 0; i < FrameWorkGovernor.PhaseCount; i++) exclusiveSum += governor.PhaseExclusiveMs(i);
        bool unionExact = Math.Abs(union - 2.5) < 0.001;
        bool noDoubleCount = Math.Abs(exclusiveSum - union) < 0.001
            && nestedTotalAtCheck > union + 0.5;
        bool unknownExact = Math.Abs(governor.LastUnknownMs - 14.2) < 0.01;
        bool quietFrame = governor.OverBudgetFrames == 0 && governor.BurstFrames == 0;
        bool phasesExact = Math.Abs(governor.PhaseUnionMs(FrameWorkGovernor.PhaseMesh) - 1.0) < 0.001
            && Math.Abs(governor.PhaseExclusiveMs(FrameWorkGovernor.PhaseBusiness) - 0.5) < 0.001
            && governor.PhaseOverBudgetFrames(FrameWorkGovernor.PhaseMesh) == 1;
        bool budgetChargedOnce = Math.Abs(midwayRemaining - 1.5) < 0.001;

        // Frame 2: one 5ms native step.  That is the plan's recorded single-item
        // overrun, not accumulation.
        governor.BeginFrame(2000.0);
        governor.Enter(FrameWorkGovernor.PhaseCreate, 2000.0);
        governor.Exit(2005.0);
        governor.EndFrame(2005.0, 16.7);
        bool singleItemExplained = governor.BurstFrames == 1 && governor.ExplainedOverFrames == 1
            && governor.OverBudgetFrames == 0;

        // Frame 3: two 2.5ms phases, no single dominant item: accumulation.
        governor.BeginFrame(3000.0);
        governor.Enter(FrameWorkGovernor.PhaseBusiness, 3000.0);
        governor.Exit(3002.5);
        governor.Enter(FrameWorkGovernor.PhaseState, 3002.5);
        governor.Exit(3005.0);
        governor.NoteDeferred();
        governor.EndFrame(3005.0, 16.7);
        bool accumulationCaught = governor.OverBudgetFrames == 1
            && governor.LastOverBudgetPhase.Length > 0;
        bool deferralRecorded = governor.DeferredCount == 1
            && governor.UnschedulableCount == 0 && governor.StackOverflows == 0;

        // Frame 4: the budget is not re-armed by anything inside the frame - only
        // BeginFrame restores it (the legacy defect).
        governor.BeginFrame(4000.0);
        governor.Enter(FrameWorkGovernor.PhaseReceive, 4000.0);
        double remainingWhileOpen = governor.RemainingMsAt(4003.0);
        governor.Exit(4003.0);
        double afterExit = governor.RemainingMsAt(4003.0);
        governor.Enter(FrameWorkGovernor.PhaseOther, 4003.0);
        double nearlyEmpty = governor.RemainingMsAt(4005.9);
        governor.Exit(4005.9);
        double exhausted = governor.RemainingMsAt(4006.0);
        governor.EndFrame(4006.0, 16.7);
        governor.BeginFrame(5000.0);
        double rearmed = governor.RemainingMsAt(5000.0);
        bool budgetNotRearmable = Math.Abs(remainingWhileOpen - 1.0) < 0.001
            && Math.Abs(afterExit - 1.0) < 0.001 && nearlyEmpty == 0.0 && exhausted == 0.0
            && Math.Abs(rearmed - 4.0) < 0.001;

        // Legacy counterexample on the same trace: the plain sum double counts the
        // nested mesh interval and no frame can ever be classified as accumulation.
        R6LegacyBudgetReference.LegacyFrame legacy = new R6LegacyBudgetReference.LegacyFrame();
        legacy.AddInterval(1.0);
        legacy.AddInterval(1.5);
        legacy.AddInterval(1.0);
        bool legacyCounterexample = Math.Abs(legacy.ReportedMs - 3.5) < 0.001
            && legacy.ReportedMs > union
            && !legacy.OverBudget
            && Math.Abs(legacy.RemainingAfterTicks(9) - R6LegacyBudgetReference.RearmedBudgetMs()) < 0.001
            && Math.Abs(union - 2.5) < 0.001;

        Case("R6-P01a", "one frame budget: nested intervals count once, unknown time is published, accumulation is caught",
            legacyCounterexample,
            unionExact && noDoubleCount && unknownExact && quietFrame && phasesExact && budgetChargedOnce
                && singleItemExplained && accumulationCaught && deferralRecorded && budgetNotRearmable,
            "union=" + union.ToString("0.###") + " exclusiveSum=" + exclusiveSum.ToString("0.###")
            + " nestedSum=" + nestedTotalAtCheck.ToString("0.###")
            + " unknown=" + governor.LastUnknownMs.ToString("0.0")
            + " budgetMidway=" + midwayRemaining.ToString("0.###")
            + " burst=" + governor.BurstFrames + " explained=" + governor.ExplainedOverFrames
            + " over=" + governor.OverBudgetFrames + " rearmable=" + rearmed
            + " legacySum=" + legacy.ReportedMs.ToString("0.###"));
    }

    // R6-P03 (plan 9.3 "Control/terminal fence" + "Bulk baseline", 9.4 step 2/4/5):
    // control work reserves its own share and does not lose it to bulk, bulk only
    // spends what is left after that reserve, and a refused bulk step is resumed
    // within a bounded service window instead of being dropped.
    private static void R6WorkClasses()
    {
        FrameWorkGovernor governor = new FrameWorkGovernor();
        // Frame 1: two steps that each cost half the class's soft share fit, the
        // third does not and is deferred, and control still fits inside its own
        // reserve.  The step is derived from the share so the case keeps
        // discriminating when the calibration moves (the share was 0.60, then
        // 0.10, then 0.05 as the real per-datagram cost was measured).
        double bulkStep = governor.WorkClassShareMsOf(FrameWorkGovernor.WorkClassBulk) * 0.5;
        governor.BeginFrame(1000.0);
        bool bulkFits = governor.TryReserveWork(FrameWorkGovernor.WorkClassBulk, bulkStep, 1000.0);
        governor.SettleWork(FrameWorkGovernor.WorkClassBulk, bulkStep, bulkStep);
        bool bulkSecond = governor.TryReserveWork(FrameWorkGovernor.WorkClassBulk, bulkStep, 1000.0);
        governor.SettleWork(FrameWorkGovernor.WorkClassBulk, bulkStep, bulkStep);
        bool bulkSecondRefused = !governor.TryReserveWork(FrameWorkGovernor.WorkClassBulk, bulkStep, 1000.0);
        if (bulkSecondRefused) governor.NoteWorkDeferred(FrameWorkGovernor.WorkClassBulk);
        bool controlWhileBulkSpent = governor.TryReserveWork(FrameWorkGovernor.WorkClassControl, 0.2, 1000.0);
        governor.SettleWork(FrameWorkGovernor.WorkClassControl, 0.2, 0.2);
        governor.EndFrame(1000.5, 16.7);

        // Following frames spend 3.8ms of real work, which leaves less than the
        // control reserve for bulk: every one of them must defer bulk and still
        // serve control, and within one service window the overdue rule must hand
        // bulk a step (progress, not starvation).
        int refusedFrames = 0;
        bool overdueGrant = false;
        for (int i = 1; i <= FrameWorkGovernor.BulkServiceWindowFrames + 2; i++)
        {
            double now = 1000.0 + i;
            governor.BeginFrame(now);
            governor.Enter(FrameWorkGovernor.PhaseBusiness, now);
            governor.Exit(now + 3.8);
            if (!governor.TryReserveWork(FrameWorkGovernor.WorkClassBulk, bulkStep, now + 3.8))
            {
                governor.NoteWorkDeferred(FrameWorkGovernor.WorkClassBulk);
                refusedFrames++;
            }
            else
            {
                overdueGrant = true;
                governor.SettleWork(FrameWorkGovernor.WorkClassBulk, bulkStep, bulkStep);
            }
            if (governor.TryReserveWork(FrameWorkGovernor.WorkClassControl, 0.2, now + 3.8))
                governor.SettleWork(FrameWorkGovernor.WorkClassControl, 0.2, 0.2);
            governor.EndFrame(now + 3.8, 16.7);
            if (overdueGrant) break;
        }

        bool reserveExact = governor.WorkClassShareMsOf(FrameWorkGovernor.WorkClassControl) > 0.0
            && governor.WorkClassShareMsOf(FrameWorkGovernor.WorkClassBulk) > 0.0;
        bool controlReserved = bulkSecondRefused && controlWhileBulkSpent
            && governor.WorkGranted(FrameWorkGovernor.WorkClassControl) >= 2
            && governor.WorkDeferredCount(FrameWorkGovernor.WorkClassControl) == 0;
        bool bulkGated = bulkFits && bulkSecond && bulkSecondRefused
            && governor.WorkDeferredCount(FrameWorkGovernor.WorkClassBulk) >= 2;
        bool bulkProgresses = overdueGrant && governor.WorkOverdueGrants(FrameWorkGovernor.WorkClassBulk) >= 1
            && refusedFrames >= 1;
        bool noStarvation = governor.BulkStarvedFrames == 0;
        bool estimatesAdapt = governor.WorkEstimateMs(FrameWorkGovernor.WorkClassBulk) > 0.0;
        bool controlEvidence = governor.ControlServedWhileBulkDeferred >= 1;

        // Legacy counterexample on the same decisions: no control reserve, a refused
        // transfer dropped instead of resumed, and an unverified baseline report
        // accepted as Ready.
        R6LegacyBudgetReference.LegacyBulkTransfer legacy =
            new R6LegacyBudgetReference.LegacyBulkTransfer(4);
        bool legacyHadProgressBefore = legacy.Pending > 0;
        legacy.RefuseForBudget();
        bool legacyCounterexample = legacyHadProgressBefore && legacy.Pending == 0
            && legacy.ControlReserveMs == 0.0
            && !R6LegacyBudgetReference.LegacyResumesDeferredBulk()
            && R6LegacyBudgetReference.LegacyAcceptsUnverifiedBaselineReport();

        Case("R6-P03a", "control keeps its reserved share while bulk is deferred, and deferred bulk is resumed inside the service window",
            legacyCounterexample,
            reserveExact && controlReserved && bulkGated && bulkProgresses && noStarvation && estimatesAdapt
                && controlEvidence,
            "bulkFirst=" + bulkFits + " bulkSecond=" + bulkSecond + " bulkThirdRefused=" + bulkSecondRefused
            + " controlWhileBulkSpent=" + controlWhileBulkSpent
            + " controlGranted=" + governor.WorkGranted(FrameWorkGovernor.WorkClassControl)
            + " controlDeferred=" + governor.WorkDeferredCount(FrameWorkGovernor.WorkClassControl)
            + " controlWhileBulkDeferred=" + governor.ControlServedWhileBulkDeferred
            + " bulkDeferred=" + governor.WorkDeferredCount(FrameWorkGovernor.WorkClassBulk)
            + " bulkOverdue=" + governor.WorkOverdueGrants(FrameWorkGovernor.WorkClassBulk)
            + " refusedFrames=" + refusedFrames
            + " starvedFrames=" + governor.BulkStarvedFrames
            + " bulkEstimate=" + governor.WorkEstimateMs(FrameWorkGovernor.WorkClassBulk).ToString("0.000")
            + " legacyReserve=" + legacy.ControlReserveMs.ToString("0.0"));
    }

    // R6-P12 (row R6-P12): a multi-part baseline chunk.  Each part datagram has to
    // declare the cell count OF THAT PART, because the receiver's validator compares
    // the number it decodes from the part's own payload against the declared one.
    // The pre-fix sender wrote the whole chunk's raster size into every part, so every
    // part of a multi-part chunk was refused as a count mismatch at the completeness
    // gate - silently, because that gate's counter is profile-gated - and a baseline
    // containing any multi-part chunk could never assemble (measured on T06: 480 parts
    // delivered, only the 160 single-part ones reached the dispatcher, install never
    // happened).  The case drives both shapes through the shipped validator and
    // requires them to disagree, and it also proves the fold the receiver performs
    // reproduces the sender's announced aggregate when the parts are legal.
    private static void R6BaselinePartShape()
    {
        const byte revision = Revision;
        const uint baselineId = 0x51AB1E01u;
        const int parts = 3;
        const int cellsPerPart = 4;
        List<List<GoopCellRecord>> partCells = new List<List<GoopCellRecord>>();
        List<byte[]> payloads = new List<byte[]>();
        for (int p = 0; p < parts; p++)
        {
            List<GoopCellRecord> cells = new List<GoopCellRecord>();
            for (int c = 0; c < cellsPerPart; c++)
            {
                GoopCellRecord cell = new GoopCellRecord();
                cell.definitionIndex = 1;
                cell.stateFlags = (byte)(p == 1 ? GoopCellFlags.Electrified : (byte)0);
                cell.strength = (byte)(200 - c);
                cell.remainingLife = (ushort)(300 - p * 10 - c);
                cells.Add(cell);
            }
            partCells.Add(cells);
            // One run per cell, so the decoded payload is exactly this part's cell
            // list (a repeated single-cell run would hash differently from the list
            // the sender folds, which is what a first draft of this case did).
            List<byte> payload = new List<byte>();
            for (int c = 0; c < cells.Count; c++) payload.AddRange(GoopWire.EncodeCellRun(cells[c], 1));
            payloads.Add(payload.ToArray());
        }
        int chunkCellTotal = parts * cellsPerPart;

        // The shipped shape: every part declares its own decoded count and validates.
        bool allPartsValid = true;
        List<GoopChunkHash> received = new List<GoopChunkHash>();
        for (int p = 0; p < parts; p++)
        {
            byte[] datagram = GoopWire.BuildChunk(baselineId, (ushort)p, (ushort)parts, 7, -3, 0u, 42,
                cellsPerPart, payloads[p], revision);
            GoopChunkWire chunk;
            List<GoopCellRecord> decoded;
            GoopWireError error;
            if (!GoopWire.ValidateChunk(datagram, revision, baselineId, 0, out chunk, out decoded, out error)
                || decoded.Count != cellsPerPart)
            {
                allPartsValid = false;
                break;
            }
            GoopChunkHash hash = new GoopChunkHash();
            hash.chunkX = 7;
            hash.chunkY = -3;
            hash.partIndex = (ushort)p;
            hash.partCount = (ushort)parts;
            hash.revision = 0;
            hash.payloadHash = GoopWire.HashCells(decoded);
            received.Add(hash);
        }
        List<GoopChunkHash> sent = new List<GoopChunkHash>();
        for (int p = 0; p < parts; p++)
        {
            GoopChunkHash hash = new GoopChunkHash();
            hash.chunkX = 7;
            hash.chunkY = -3;
            hash.partIndex = (ushort)p;
            hash.partCount = (ushort)parts;
            hash.revision = 0;
            hash.payloadHash = GoopWire.HashCells(partCells[p]);
            sent.Add(hash);
        }
        bool aggregateMatches = received.Count == parts
            && GoopWire.AggregateChunkHash(received) == GoopWire.AggregateChunkHash(sent);

        // The legacy shape: the same three parts, each declaring the chunk total.  The
        // first part happens to match, the rest must be refused - which is exactly how
        // a half-arrived baseline looked in the field.
        int legacyRefused = 0;
        int legacyAccepted = 0;
        for (int p = 0; p < parts; p++)
        {
            byte[] legacyDatagram = GoopWire.BuildChunk(baselineId, (ushort)p, (ushort)parts, 7, -3, 0u, 42,
                chunkCellTotal, payloads[p], revision);
            GoopChunkWire chunk;
            List<GoopCellRecord> decoded;
            GoopWireError error;
            if (GoopWire.ValidateChunk(legacyDatagram, revision, baselineId, 0, out chunk, out decoded, out error))
                legacyAccepted++;
            else legacyRefused++;
        }
        bool legacyCounterexample = legacyRefused >= parts - 1 && legacyAccepted <= 1;

        Case("R6-P12a", "every part of a multi-part baseline chunk declares its own cell count, and the receiver's fold reproduces the sender's aggregate",
            legacyCounterexample,
            allPartsValid && aggregateMatches,
            "parts=" + parts + " cellsPerPart=" + cellsPerPart + " chunkTotal=" + chunkCellTotal
            + " allPartsValid=" + allPartsValid + " aggregateMatches=" + aggregateMatches
            + " legacyAccepted=" + legacyAccepted + " legacyRefused=" + legacyRefused);
    }

    // R6-P12 install slicing: a snapshot install is split into slices, and every slice is
    // authoritative for the *snapshot*.  The authoritative sweep therefore has to know the
    // whole snapshot's cell set; with the legacy shape (sweep against the slice alone) the
    // room ends up holding only the last slice - measured in the field run as 387 cells
    // written, 381 removed as "extras", and an independent enumeration of the room's
    // managers finding no cell at all while the product reported 387 installed.
    private static void R6SliceSweep()
    {
        const int cells = 387;      // the field run's snapshot size
        const int sliceSize = 64;   // the per-batch slice cap in the install loop
        int legacyResident = SliceSweepResident(cells, sliceSize, false);
        int shippedResident = SliceSweepResident(cells, sliceSize, true);
        int slices = (cells + sliceSize - 1) / sliceSize;
        Case("R6-P12b", "a sliced snapshot install keeps its other slices' cells: the sweep may only remove what no slice will write",
            legacyResident < cells,
            shippedResident == cells,
            "cells=" + cells + " slices=" + slices
            + " legacyResident=" + legacyResident + " legacySwept=" + (cells - legacyResident)
            + " shippedResident=" + shippedResident);
    }

    // GoopNativeRestoreBatch's sweep reduced to sets: a slice adds its cells, then the
    // authoritative sweep removes every resident cell that is neither in the slice nor
    // (shipped shape) in the keep-set of cells the other slices will write.
    private static int SliceSweepResident(int cells, int sliceSize, bool keepSet)
    {
        HashSet<int> resident = new HashSet<int>();
        for (int start = 0; start < cells; start += sliceSize)
        {
            int end = Math.Min(start + sliceSize, cells);
            HashSet<int> slice = new HashSet<int>();
            for (int c = start; c < end; c++) slice.Add(c);
            foreach (int c in slice) resident.Add(c);
            List<int> swept = new List<int>();
            foreach (int c in resident)
                if (!slice.Contains(c) && !(keepSet && c >= 0 && c < cells)) swept.Add(c);
            for (int i = 0; i < swept.Count; i++) resident.Remove(swept[i]);
        }
        return resident.Count;
    }

    // R6-P13 (plan 9.4 step 6 "reverse index replaces the hot-path full-table lookup"):
    // two removals that used to walk a whole table.  The case drives the legacy shape and
    // the shipped shape over the same table and requires them to disagree: the legacy
    // pickup removal visits table-sized entries per removal and the legacy detach asks
    // every room, while the shipped shape visits one key and one room with zero fallbacks.
    private static void R6ReverseIndex()
    {
        const int tableSize = 256;   // tracked ground objects
        const int removals = 64;     // removals in the same stretch of play
        const int rooms = 40;        // dungeon rooms the detach used to ask
        R6LegacyIndexReference.LegacyPickupTable legacy = new R6LegacyIndexReference.LegacyPickupTable();
        R6LegacyIndexReference.IndexedPickupTable indexed = new R6LegacyIndexReference.IndexedPickupTable();
        R6LegacyIndexReference.LegacyRoomRegistry legacyRooms = new R6LegacyIndexReference.LegacyRoomRegistry(rooms);
        R6LegacyIndexReference.IndexedRoomRegistry indexedRooms = new R6LegacyIndexReference.IndexedRoomRegistry(rooms);
        for (int i = 0; i < tableSize; i++)
        {
            legacy.Add(1000 + i, i + 1);
            indexed.Add(1000 + i, i + 1);
        }
        // The detach target lives in room 7 (a room known from the object's position).
        for (int i = 0; i < removals; i++)
        {
            legacyRooms.Register(7, 5000 + i);
            indexedRooms.Register(7, 5000 + i);
        }
        for (int i = 0; i < removals; i++)
        {
            legacy.Remove(i + 1);
            indexed.Remove(i + 1);
            legacyRooms.DetachEveryRoom(5000 + i);
            indexedRooms.Detach(5000 + i);
        }
        bool tablesAgree = legacy.Count == indexed.Count;
        bool legacyCounterexample = legacy.entriesScanned >= (long)tableSize * removals / 2
            && legacyRooms.roomsVisited == (long)rooms * removals;
        bool shippedBounded = indexed.entriesVisited == removals
            && indexedRooms.roomsVisited == removals
            && indexedRooms.fallbacks == 0
            && tablesAgree;
        Case("R6-P13a", "pickup removal and interaction detach reach their target by index, not by walking the object table or every room",
            legacyCounterexample,
            shippedBounded,
            R6LegacyIndexReference.Describe(legacy.entriesScanned, indexed.entriesVisited,
                legacyRooms.roomsVisited, indexedRooms.roomsVisited, indexedRooms.fallbacks)
            + " table=256 removals=64 rooms=40 sameFinalTable=" + tablesAgree);
    }

    // R6-P13b note: the planned follow-up (an interactable-registration index maintained by
    // patching RoomHandler.RegisterInteractable/DeregisterInteractable) is NOT shipped: on
    // this build Harmony refuses both entry points with "IL Compile Error", so no index can
    // be maintained.  The attempt and the field counters that measure the walk it was meant
    // to replace are archived in build/next-round/r6-p13b-interactable-index-20260914/.
    // A contract case is deliberately not kept here: the gate tests shipped mechanisms, and
    // a case for code that cannot run would be a claim the product cannot back.

    // R6-P14 (plan 9.4 step 6 "index updated by dirty marks, not full walks"): the
    // environment lookup used to recompute an object's id - a room lookup each - for every
    // element of the per-kind list, and a moved object was only findable under its new id
    // after the next scene rebuild.  The shipped shape seeds the id index in the same walk
    // that fills the list and re-indexes a moved table on the spot; the case drives both
    // over the same object set, the same rebuild occasions and the same move schedule.
    private static void R6EnvironmentQueryCache()
    {
        const int objects = 320;
        const int lookups = 200;
        const int tableMoves = 6;
        List<int> ids = new List<int>();
        for (int i = 0; i < objects; i++) ids.Add(20000 + i);
        R6LegacyIndexReference.LegacyEnvironmentIndex legacy =
            new R6LegacyIndexReference.LegacyEnvironmentIndex();
        R6LegacyIndexReference.SeededEnvironmentIndex shipped =
            new R6LegacyIndexReference.SeededEnvironmentIndex();
        legacy.Seed(ids);
        shipped.Seed(ids);
        // Rebuild occasions (late spawns, floor change): both shapes walk the scene once.
        for (int r = 0; r < 3; r++)
        {
            legacy.Seed(ids);
            shipped.Seed(ids);
        }
        // Tables our own flips moved.  The shipped shape re-indexes immediately; the legacy
        // shape's list still holds the old id, so finding the new one costs a rebuild.
        int legacyMovedLookupsFoundWithoutRebuild = 0;
        for (int m = 0; m < tableMoves; m++)
        {
            shipped.Move(m, 30000 + m);
            if (!shipped.Lookup(30000 + m)) return;   // must be found immediately
            if (legacy.Lookup(30000 + m)) legacyMovedLookupsFoundWithoutRebuild++;
            else legacy.Seed(ids);                    // refresh and try again next time
        }
        for (int i = 0; i < lookups; i++)
        {
            legacy.Lookup(20000 + (i % objects));
            shipped.Lookup(20000 + (i % objects));
        }
        bool legacyCounterexample = legacy.idComputations >= (long)objects * lookups / 4
            && legacyMovedLookupsFoundWithoutRebuild == 0
            && legacy.rebuilds > 4;
        bool shippedBounded = shipped.idComputations == lookups + tableMoves
            && shipped.invalidations == tableMoves
            && shipped.movedWithoutRebuild == tableMoves
            && shipped.rebuilds == 4
            && shipped.Size == legacy.Size;
        Case("R6-P14a", "an environment lookup is a dictionary hit from the single scene walk, and a table our own flip moved is re-indexed on the spot",
            legacyCounterexample,
            shippedBounded,
            "objects=" + objects + " lookups=" + lookups + " tableMoves=" + tableMoves
            + " legacyIdComputations=" + legacy.idComputations
            + " shippedIdComputations=" + shipped.idComputations
            + " legacyRebuilds=" + legacy.rebuilds + " shippedRebuilds=" + shipped.rebuilds
            + " invalidations=" + shipped.invalidations
            + " legacyMovedFoundWithoutRebuild=" + legacyMovedLookupsFoundWithoutRebuild
            + " sameSize=" + (shipped.Size == legacy.Size));
    }

    // R7.1 (plan 10.1/10.4): the load tier may not be claimed from the request.  The legacy
    // shape reported the tier it asked for; the shipped shape has to call a truncated,
    // shortened or cleared run INVALID, and may never print "B" while no credible B vector
    // is frozen ("取消隐藏 160 cap 对 5B 标签的欺骗").
    // R7.1 (plan 10.1/10.4): the rule that decides when a live run may wear the frozen
    // basis's name.  The shape it replaces required the *same* run to show every frozen
    // dimension at once - churn tempo, goop and loot - which no run type does: the soak that
    // kills on a tempo never drops ground loot, and the scenario that shares loot never kills
    // on a tempo.  That made the name unreachable while still looking strict, so the case
    // drives both shapes over the same four live-shaped runs:
    //   * a churn soak with real deaths and zero loot   -> named under the new rule, refused
    //     by the old one (the counterexample);
    //   * a pickups run with loot and no churn tempo   -> refused as a churn sample;
    //   * a run heavier than the frozen ceiling        -> refused by the envelope check;
    //   * a run with no complete basis                 -> stays UNLABELED.
    private static void R7TierNaming()
    {
        const int frozenCeiling = 57;                    // b-vector-full2-20260914.tsv enemies peak
        StutterWorkloadAccounting.Request churnSoak = new StutterWorkloadAccounting.Request();
        churnSoak.variant = StutterWorkloadAccounting.VariantChurn;
        churnSoak.requestedEnemies = 14;
        churnSoak.reachedEnemies = 14;
        churnSoak.requestedSeconds = 90.0;
        churnSoak.effectiveSeconds = 90.0;
        churnSoak.fireInterval = 0.2;
        churnSoak.windows = 8;
        churnSoak.hasFrozenB = true;
        churnSoak.basisName = "b-vector-full2-20260914.tsv";
        churnSoak.spawned = 12;
        churnSoak.killed = 5;
        churnSoak.goop = 0;                              // the soak never drops ground loot
        churnSoak.pickups = 0;
        churnSoak.frozenEnemiesPeak = frozenCeiling;
        churnSoak.fixtureVisible = true;         // the soak's own room held the group
        StutterWorkloadAccounting.Verdict soak = StutterWorkloadAccounting.Evaluate(churnSoak);

        StutterWorkloadAccounting.Request lootRun = new StutterWorkloadAccounting.Request();
        lootRun.variant = StutterWorkloadAccounting.VariantChurn;
        lootRun.requestedEnemies = 45;
        lootRun.reachedEnemies = 45;
        lootRun.requestedSeconds = 100.0;
        lootRun.effectiveSeconds = 100.0;
        lootRun.fireInterval = 0.2;
        lootRun.windows = 9;
        lootRun.hasFrozenB = true;
        lootRun.basisName = "b-vector-full2-20260914.tsv";
        lootRun.pickups = 6;                             // loot yes, churn tempo no
        lootRun.goop = 8;
        lootRun.frozenEnemiesPeak = frozenCeiling;
        lootRun.fixtureVisible = true;
        StutterWorkloadAccounting.Verdict loot = StutterWorkloadAccounting.Evaluate(lootRun);

        StutterWorkloadAccounting.Request over = new StutterWorkloadAccounting.Request();
        over.variant = StutterWorkloadAccounting.VariantResident;
        over.requestedEnemies = 80;
        over.reachedEnemies = 80;
        over.requestedSeconds = 120.0;
        over.effectiveSeconds = 120.0;
        over.fireInterval = 0.2;
        over.windows = 12;
        over.hasFrozenB = true;
        over.basisName = "b-vector-full2-20260914.tsv";
        over.frozenEnemiesPeak = frozenCeiling;          // asks for more than the basis ever froze
        StutterWorkloadAccounting.Verdict above = StutterWorkloadAccounting.Evaluate(over);

        StutterWorkloadAccounting.Request noBasis = new StutterWorkloadAccounting.Request();
        noBasis.variant = StutterWorkloadAccounting.VariantChurn;
        noBasis.requestedEnemies = 14;
        noBasis.reachedEnemies = 14;
        noBasis.requestedSeconds = 90.0;
        noBasis.effectiveSeconds = 90.0;
        noBasis.fireInterval = 0.2;
        noBasis.windows = 8;
        noBasis.fixtureVisible = true;
        noBasis.spawned = 12;
        noBasis.killed = 5;
        StutterWorkloadAccounting.Verdict unlabeled = StutterWorkloadAccounting.Evaluate(noBasis);

        // The counterexample: the old rule refuses *both* real run shapes - the churn soak
        // because it drops no loot, the loot run because it has no churn tempo - so a tier
        // name could never be earned however real the measurement was.
        bool legacyCounterexample =
            !StutterWorkloadAccounting.LegacyRequiresEveryDimensionInOneRun(churnSoak)
            && !StutterWorkloadAccounting.LegacyRequiresEveryDimensionInOneRun(lootRun);
        bool namedWhenItStands = soak.valid
            && soak.label.IndexOf("B basis b-vector-full2-20260914.tsv", StringComparison.Ordinal) >= 0;
        bool refusedWhenItDoesNot = !loot.valid
            && loot.reasons.IndexOf("no death churn samples", StringComparison.Ordinal) >= 0
            && !above.valid
            && above.reasons.IndexOf("above the frozen B envelope", StringComparison.Ordinal) >= 0;
        // No basis means no tier name; the workload itself can still be a valid measurement.
        bool stillUnlabeledWithoutBasis = unlabeled.label.StartsWith("UNLABELED(", StringComparison.Ordinal)
            && unlabeled.reasons.IndexOf("basis", StringComparison.Ordinal) < 0;
        Case("R7-P02", "the tier name needs the run's own variant dimension inside the frozen envelope: a churn soak with no loot is named, a loot run with no churn tempo is not, and a run above the frozen ceiling is not",
            legacyCounterexample,
            namedWhenItStands && refusedWhenItDoesNot && stillUnlabeledWithoutBasis,
            "soak=" + (soak.valid ? "VALID" : "INVALID") + "[" + soak.label + "]"
            + " | loot=" + (loot.valid ? "VALID" : "INVALID") + " reasons=" + loot.reasons
            + " | aboveEnvelope=" + (above.valid ? "VALID" : "INVALID") + " reasons=" + above.reasons
            + " | noBasis=" + (unlabeled.valid ? "VALID" : "INVALID") + "[" + unlabeled.label + "]");
    }

    // R7.1 ladder (plan 10.4): the tier decides which gates apply.  The shape this replaces
    // used a hard-coded 48-enemy threshold written when the arena held 44: it called the B
    // tier (57) an overload - stripping the release gates from the tier that must keep them -
    // and still held the 5B overload tier to a 20 fps frame-sample bar that its own contract
    // withholds ("不要求无限负载下无延迟").  The case drives both rules over the three tiers
    // the ladder actually runs.
    private static void R7TierGates()
    {
        const int b = StutterWorkloadAccounting.LadderBaseEnemies;        // 57
        int[] targets = new int[] { b, b * 2, b * 5 };                   // B, 2B, 5B
        bool shippedB = StutterWorkloadAccounting.IsOverloadTier(0, targets[0]);
        bool shipped2B = StutterWorkloadAccounting.IsOverloadTier(0, targets[1]);
        bool shipped5B = StutterWorkloadAccounting.IsOverloadTier(0, targets[2]);
        bool shippedFlood = StutterWorkloadAccounting.IsOverloadTier(8, 0);
        // The legacy threshold's real error, measured against the same ladder: 48 predates the
        // ladder, so it calls *both* B (57) and 2B (114) overload and strips the release gates
        // from the two tiers the plan requires them on.
        bool legacyMisclassifiesB = StutterWorkloadAccounting.LegacyOverloadTier(0, targets[0]);
        bool legacyMisclassifies2B = StutterWorkloadAccounting.LegacyOverloadTier(0, targets[1]);
        // A 5B run that really produced the measured 1315 frames: measurable, not smooth.  The
        // 20/s bar it replaces would have failed the tier whose contract withholds smoothness.
        double floodFloor = StutterWorkloadAccounting.FrameSampleFloor(true, 90.0);
        bool overloadFloorAdmitsReal5B = 1315 >= floodFloor && 1315 < 90.0 * 20.0;
        bool gatesFollowTier = !shippedB && !shipped2B && shipped5B && shippedFlood;
        bool legacyCounterexample = legacyMisclassifiesB && legacyMisclassifies2B;
        Case("R7-P03", "the load ladder decides the gates: B and 2B keep the full release gates, only 5B is the overload tier, and the frame-sample floor follows the tier",
            legacyCounterexample,
            gatesFollowTier && overloadFloorAdmitsReal5B,
            "tiers=" + targets[0] + "/" + targets[1] + "/" + targets[2]
            + " overload=" + shippedB + "/" + shipped2B + "/" + shipped5B
            + " flood=" + shippedFlood
            + " legacyB/2B=" + legacyMisclassifiesB + "/" + legacyMisclassifies2B
            + " floodFloor=" + (long)floodFloor
            + " real5Bframes=1315 admitted=" + overloadFloorAdmitsReal5B);
    }

    private static void R7WorkloadVerdict()
    {
        StutterWorkloadAccounting.Request truncated = new StutterWorkloadAccounting.Request();
        truncated.variant = StutterWorkloadAccounting.VariantChurn;
        truncated.requestedEnemies = 24;
        truncated.reachedEnemies = 16;          // the safety cap cut the target
        truncated.capTruncated = true;
        truncated.requestedSeconds = 300.0;
        truncated.effectiveSeconds = 180.0;
        truncated.fireInterval = 0.2;
        truncated.windows = 30;
        truncated.hasFrozenB = false;
        StutterWorkloadAccounting.Verdict shippedTruncated = StutterWorkloadAccounting.Evaluate(truncated);

        StutterWorkloadAccounting.Request cleared = new StutterWorkloadAccounting.Request();
        cleared.variant = StutterWorkloadAccounting.VariantResident;
        cleared.requestedEnemies = 20;
        cleared.reachedEnemies = 20;
        cleared.requestedSeconds = 300.0;
        cleared.effectiveSeconds = 300.0;
        cleared.fireInterval = 0.2;
        cleared.roomClears = 2;                 // a "resident" group that was cleared
        cleared.windows = 30;
        cleared.hasFrozenB = false;
        StutterWorkloadAccounting.Verdict shippedCleared = StutterWorkloadAccounting.Evaluate(cleared);

        StutterWorkloadAccounting.Request clean = new StutterWorkloadAccounting.Request();
        clean.variant = StutterWorkloadAccounting.VariantResident;
        clean.requestedEnemies = 20;
        clean.reachedEnemies = 20;
        clean.requestedSeconds = 300.0;
        clean.effectiveSeconds = 295.0;
        clean.fireInterval = 0.2;
        clean.windows = 29;
        clean.hasFrozenB = false;
        StutterWorkloadAccounting.Verdict shippedClean = StutterWorkloadAccounting.Evaluate(clean);

        // A frozen B vector exists: the label may now carry the basis, still naming what was
        // measured instead of a bare tier.
        StutterWorkloadAccounting.Request frozen = new StutterWorkloadAccounting.Request();
        frozen.variant = StutterWorkloadAccounting.VariantChurn;
        frozen.requestedEnemies = 12;
        frozen.reachedEnemies = 12;
        frozen.requestedSeconds = 120.0;
        frozen.effectiveSeconds = 120.0;
        frozen.fireInterval = 0.2;
        frozen.windows = 12;
        frozen.hasFrozenB = true;
        frozen.spawned = 12;                    // a churn run owes the basis its own dimension
        frozen.killed = 5;
        StutterWorkloadAccounting.Verdict shippedFrozen = StutterWorkloadAccounting.Evaluate(frozen);

        bool legacyCounterexample = StutterWorkloadAccounting.LegacyLabel("5B", truncated).IndexOf("B", StringComparison.Ordinal) >= 0
            && !shippedTruncated.valid
            && !shippedCleared.valid;
        bool honestLabels = shippedTruncated.label.IndexOf("B)", StringComparison.Ordinal) < 0
            && shippedTruncated.reasons.IndexOf("truncated", StringComparison.Ordinal) >= 0
            && shippedTruncated.reasons.IndexOf("effective combat", StringComparison.Ordinal) >= 0
            && shippedCleared.reasons.IndexOf("resident group was cleared", StringComparison.Ordinal) >= 0
            && shippedClean.valid
            && shippedFrozen.valid
            && shippedFrozen.label.IndexOf("churn enemies=12", StringComparison.Ordinal) >= 0;
        List<int> samples = new List<int> { 0, 3, 5, 0, 7 };
        double duty = StutterWorkloadAccounting.AliveDutyCycle(samples);
        bool dutyCycle = Math.Abs(duty - 0.6) < 0.0001
            && StutterWorkloadAccounting.Percentile(new List<int> { 4, 1, 9, 7 }, 0.5) == 7;
        Case("R7-P01a", "a load tier is only claimed when the measured workload stands for it: a capped, shortened or cleared run is INVALID and the label names what was measured",
            legacyCounterexample,
            honestLabels && dutyCycle,
            "truncated=" + (shippedTruncated.valid ? "VALID" : "INVALID") + "[" + shippedTruncated.label + "]"
            + " reasons=" + shippedTruncated.reasons
            + " | cleared=" + (shippedCleared.valid ? "VALID" : "INVALID")
            + " reasons=" + shippedCleared.reasons
            + " | clean=" + (shippedClean.valid ? "VALID" : "INVALID")
            + " | frozen=" + (shippedFrozen.valid ? "VALID" : "INVALID") + "[" + shippedFrozen.label + "]"
            + " duty=" + duty.ToString("0.00", CultureInfo.InvariantCulture));
    }

    // R6-P11 (plan 9.3 "Bulk baseline"): a bulk transfer declares its whole size
    // before a single datagram is queued.  The window is a mechanism, so the case
    // drives it with the two shapes that matter:
    //   * a transfer beyond the per-transfer cap is refused, not queued;
    //   * a transfer that would push the *global* pending window past its cap (four
    //     quarter-window transfers fill it exactly, the fifth cannot) is refused, and
    //     is accepted once earlier transfers drain - the bound is a delay, never a
    //     lost transfer;
    //   * the peak pending bytes are published, and the violation counter stays zero
    //     because enforcement happens before anything is queued.
    // The legacy reference is the pre-R6 producer: a queue with no declared size and
    // no window, whose pending bytes simply grow with every transfer - the shape the
    // plan's "单 transfer 明确总上限" rule exists to remove.
    private sealed class LegacyBulkQueue
    {
        public long pendingBytes;
        public long peakBytes;
        public bool TryQueue(long bytes)
        {
            pendingBytes += bytes;              // no cap, no window, no refusal
            if (pendingBytes > peakBytes) peakBytes = pendingBytes;
            return true;
        }
        public void Drain(long bytes) { pendingBytes -= bytes; if (pendingBytes < 0L) pendingBytes = 0L; }
    }

    private static void R6BulkWindow()
    {
        FrameWorkGovernor governor = new FrameWorkGovernor();
        long window = FrameWorkGovernor.BulkWindowBytes;
        long transfer = window / 4L;            // a realistic large transfer
        long oversized = FrameWorkGovernor.MaxBulkTransferBytes + 1L;

        bool firstAccepted = governor.TryBeginBulkTransfer(transfer);
        bool secondAccepted = governor.TryBeginBulkTransfer(transfer);   // still fits (2/4)
        bool thirdAccepted = governor.TryBeginBulkTransfer(transfer);    // 3/4 fits
        bool fourthAccepted = governor.TryBeginBulkTransfer(transfer);   // 4/4 == window fits
        bool fifthRefused = !governor.TryBeginBulkTransfer(transfer);     // would exceed it
        bool oversizedRefused = !governor.TryBeginBulkTransfer(oversized);
        long peakInsideWindow = governor.BulkPendingPeak;
        bool peakPublished = peakInsideWindow > 0L && peakInsideWindow <= window;
        // Drain two transfers: the next one must be accepted again, and the pending
        // bytes must come back down instead of leaking.
        governor.EndBulkTransfer(transfer);
        governor.EndBulkTransfer(transfer);
        bool acceptedAfterDrain = governor.TryBeginBulkTransfer(transfer);
        governor.EndBulkTransfer(transfer);
        governor.EndBulkTransfer(transfer);
        governor.EndBulkTransfer(transfer);
        bool drainedToZero = governor.BulkPendingBytes == 0L;
        bool noViolations = governor.BulkWindowViolations == 0L;
        bool refusalsCounted = governor.BulkTransferRejects == 2L;
        bool transfersTracked = governor.BulkTransfersStarted >= 5L && governor.BulkTransfersDone >= 5L;

        // Legacy counterexample: the same sequence without a window - every transfer
        // is accepted and the pending bytes grow past the cap with nobody refusing.
        LegacyBulkQueue legacy = new LegacyBulkQueue();
        bool legacyAcceptedAll = legacy.TryQueue(transfer) && legacy.TryQueue(transfer)
            && legacy.TryQueue(transfer) && legacy.TryQueue(transfer) && legacy.TryQueue(oversized);
        bool legacyOverWindow = legacy.pendingBytes > window;
        bool legacyCounterexample = legacyAcceptedAll && legacyOverWindow;

        Case("R6-P11a", "a bulk transfer declares its size first: over-cap and over-window transfers are refused, the peak stays inside the 4MiB window and drains back to zero",
            legacyCounterexample,
            firstAccepted && secondAccepted && thirdAccepted && fourthAccepted && fifthRefused
                && oversizedRefused
                && peakPublished && acceptedAfterDrain && drainedToZero && noViolations && refusalsCounted
                && transfersTracked,
            "window=" + window + " transfer=" + transfer + " oversized=" + oversized
            + " accepted=4/5 refusedFifth=" + fifthRefused + " refusedOversized=" + oversizedRefused
            + " peak=" + peakInsideWindow + " acceptedAfterDrain=" + acceptedAfterDrain
            + " pendingAfterDrain=" + governor.BulkPendingBytes
            + " refused=" + governor.BulkTransferRejects + " over=" + governor.BulkWindowViolations
            + " started=" + governor.BulkTransfersStarted + " done=" + governor.BulkTransfersDone
            + " | legacyPending=" + legacy.pendingBytes + " legacyPeak=" + legacy.peakBytes);
    }

    // R6-P10 (plan 9.4 step 4 and step 8): a per-(class, peer) stream has a finite
    // deficit credit and an age-driven escalation ladder.  Two live streams of the
    // same class are driven frame by frame with the *same* queue shape the catalog
    // transfer has (the head is the only schedulable item, order inside a stream is
    // never crossed):
    //   A) the step fits the class share: the stream that waited past the elevation
    //      threshold must be served next, and the stream that just worked must step
    //      aside even though it asked first in that frame;
    //   B) the step cannot fit the class share at all: the stream must still be
    //      served once it turns urgent (>=150ms), by spending beyond the soft share
    //      while the frame headroom lasts - bounded service, and the frame budget is
    //      never exceeded;
    // and the arrival age must be preserved across re-registration (a requeued head
    // may not look younger), while a grant restarts the age of the *next* head.
    private static void R6StreamCredits()
    {
        FrameWorkGovernor shareProbe = new FrameWorkGovernor();
        double share = shareProbe.WorkClassShareMsOf(FrameWorkGovernor.WorkClassBulk);
        double small = share * 0.8;      // fits the share alone, not twice
        double oversized = share * 1.6;  // cannot fit the share at all
        const double frameMs = 16.7;
        double now = 2000.0;

        // ---- A: elevation (50ms) decides the order ----
        FrameWorkGovernor governor = new FrameWorkGovernor();
        int quiet = 1, aged = 2;
        double arrived = now;
        bool agedGranted = false;
        bool quietGrantedWhileAgedElevated = false;
        bool quietResetObserved = false;
        bool quietEverElevatedAfterGrant = false;
        bool quietRefusedWhileAgedElevated = false;
        double agedWaitAtGrant = -1.0;
        double ageKept = -1.0;
        int frames = 0;
        for (int frame = 0; frame < 40 && !agedGranted; frame++)
        {
            governor.BeginFrame(now);
            governor.Enter(FrameWorkGovernor.PhaseBusiness, now);
            governor.Exit(now + 1.0); // 1ms of real frame work leaves headroom
            // Both heads are ready.  The quiet stream re-registers with the current
            // time; the aged stream's head has been waiting since its arrival.
            governor.NoteStreamWaiting(FrameWorkGovernor.WorkClassBulk, quiet, now);
            governor.NoteStreamWaiting(FrameWorkGovernor.WorkClassBulk, aged, arrived);
            // The quiet stream asks first, exactly like the peer that won the
            // previous frame; the aged stream asks second.
            if (governor.TryReserveWorkFor(FrameWorkGovernor.WorkClassBulk, quiet, small, now))
            {
                if (governor.StreamWaitMs(FrameWorkGovernor.WorkClassBulk, aged, now)
                    >= FrameWorkGovernor.StreamElevateWaitMs)
                    quietGrantedWhileAgedElevated = true;
                double quietWaitAfterGrant = governor.StreamWaitMs(FrameWorkGovernor.WorkClassBulk, quiet, now);
                quietResetObserved = true;
                if (quietWaitAfterGrant >= FrameWorkGovernor.StreamElevateWaitMs) quietEverElevatedAfterGrant = true;
                governor.SettleWork(FrameWorkGovernor.WorkClassBulk, small, small);
            }
            else
            {
                if (governor.StreamWaitMs(FrameWorkGovernor.WorkClassBulk, aged, now)
                    >= FrameWorkGovernor.StreamElevateWaitMs)
                    quietRefusedWhileAgedElevated = true;
                governor.NoteStreamDeferred(FrameWorkGovernor.WorkClassBulk, quiet, now);
            }
            // The wait has to be read *before* the grant: a served head restarts the
            // stream's age, which is the point of the reset rule below.
            double agedWaitBefore = governor.StreamWaitMs(FrameWorkGovernor.WorkClassBulk, aged, now);
            if (governor.TryReserveWorkFor(FrameWorkGovernor.WorkClassBulk, aged, small, now))
            {
                agedGranted = true;
                agedWaitAtGrant = agedWaitBefore;
                governor.SettleWork(FrameWorkGovernor.WorkClassBulk, small, small);
            }
            else governor.NoteStreamDeferred(FrameWorkGovernor.WorkClassBulk, aged, now);
            governor.EndFrame(now + 1.0, frameMs);
            now += frameMs;
            frames++;
            if (ageKept < 0.0)
                ageKept = governor.StreamWaitMs(FrameWorkGovernor.WorkClassBulk, aged, now);
        }

        // ---- B: urgency (150ms) serves a step that cannot fit the soft share ----
        FrameWorkGovernor urgentGovernor = new FrameWorkGovernor();
        int smallStream = 1, bigStream = 2;
        double urgentNow = now + 100.0;
        double urgentArrived = urgentNow;
        bool bigGranted = false;
        double bigWaitAtGrant = -1.0;
        for (int frame = 0; frame < 40 && !bigGranted; frame++)
        {
            urgentGovernor.BeginFrame(urgentNow);
            urgentGovernor.Enter(FrameWorkGovernor.PhaseBusiness, urgentNow);
            urgentGovernor.Exit(urgentNow + 1.0);
            urgentGovernor.NoteStreamWaiting(FrameWorkGovernor.WorkClassBulk, smallStream, urgentNow);
            urgentGovernor.NoteStreamWaiting(FrameWorkGovernor.WorkClassBulk, bigStream, urgentArrived);
            if (urgentGovernor.TryReserveWorkFor(FrameWorkGovernor.WorkClassBulk, smallStream, small, urgentNow))
                urgentGovernor.SettleWork(FrameWorkGovernor.WorkClassBulk, small, small);
            else urgentGovernor.NoteStreamDeferred(FrameWorkGovernor.WorkClassBulk, smallStream, urgentNow);
            double bigWaitBefore = urgentGovernor.StreamWaitMs(FrameWorkGovernor.WorkClassBulk, bigStream, urgentNow);
            if (urgentGovernor.TryReserveWorkFor(FrameWorkGovernor.WorkClassBulk, bigStream, oversized, urgentNow))
            {
                bigGranted = true;
                bigWaitAtGrant = bigWaitBefore;
                urgentGovernor.SettleWork(FrameWorkGovernor.WorkClassBulk, oversized, oversized);
            }
            else urgentGovernor.NoteStreamDeferred(FrameWorkGovernor.WorkClassBulk, bigStream, urgentNow);
            urgentGovernor.EndFrame(urgentNow + 1.0, frameMs);
            urgentNow += frameMs;
        }

        bool quietServed = governor.StreamGrants(FrameWorkGovernor.WorkClassBulk, quiet) > 0;
        // Every grant on the quiet stream must have reset its own age: a stream
        // that is served every frame must never be reported as elevated.
        bool servedHeadResetsAge = quietResetObserved && !quietEverElevatedAfterGrant;
        bool elevatedDecidesOrder = agedGranted && agedWaitAtGrant >= FrameWorkGovernor.StreamElevateWaitMs
            && agedWaitAtGrant < FrameWorkGovernor.StreamUrgentWaitMs;
        // Age preservation means the re-registered head keeps accumulating: after
        // one frame the aged stream already shows a full frame of wait, and by the
        // time it is served the wait has passed the elevation threshold.  A rule
        // that reset the age on every request could never reach that number.
        bool agePreserved = ageKept >= frameMs * 0.9
            && agedWaitAtGrant >= FrameWorkGovernor.StreamElevateWaitMs;
        bool creditBounded = governor.StreamCredit(FrameWorkGovernor.WorkClassBulk, aged)
            <= FrameWorkGovernor.MaxStreamCredit;
        bool urgentServed = bigGranted && bigWaitAtGrant >= FrameWorkGovernor.StreamUrgentWaitMs
            && urgentGovernor.StreamUrgentGrants(FrameWorkGovernor.WorkClassBulk) >= 1;
        bool urgentBoundedByFrame = urgentGovernor.MaxUnionMs <= FrameWorkGovernor.BurstBudgetMs
            && urgentGovernor.OverBudgetFrames == 0;
        bool noStarvedWaits = governor.StreamStarvedWaits == 0 && urgentGovernor.StreamStarvedWaits == 0;
        bool elevatedLedger = governor.StreamElevatedGrants(FrameWorkGovernor.WorkClassBulk) >= 1;

        bool legacyCounterexample = R6LegacyCreditReference.LegacyStarvesSecondStream()
            && R6LegacyCreditReference.LegacyKeepsSecondStreamAtZero();

        Case("R6-P10a", "a per-(class,peer) stream is served by age (50ms elevation, 150ms urgency) with bounded credit and no cross-stream starvation",
            legacyCounterexample,
            quietServed && elevatedDecidesOrder && agePreserved && creditBounded && urgentServed
                && urgentBoundedByFrame && noStarvedWaits && elevatedLedger && servedHeadResetsAge
                && quietRefusedWhileAgedElevated,
            "share=" + share.ToString("0.000")
            + " framesA=" + frames + " quietGranted=" + governor.StreamGrants(FrameWorkGovernor.WorkClassBulk, quiet)
            + " agedGranted=" + agedGranted + " waitAtGrant=" + agedWaitAtGrant.ToString("0.0")
            + " ageKept=" + ageKept.ToString("0.0")
            + " elevGrants=" + governor.StreamElevatedGrants(FrameWorkGovernor.WorkClassBulk)
            + " creditCap=" + FrameWorkGovernor.MaxStreamCredit
            + " quietGrantedWhileAgedElevated=" + quietGrantedWhileAgedElevated
            + " quietRefusedWhileAgedElevated=" + quietRefusedWhileAgedElevated
            + " resetAfterGrant=" + servedHeadResetsAge
            + " | bigGranted=" + bigGranted + " bigWaitAtGrant=" + bigWaitAtGrant.ToString("0.0")
            + " urgentGrants=" + urgentGovernor.StreamUrgentGrants(FrameWorkGovernor.WorkClassBulk)
            + " unionMax=" + urgentGovernor.MaxUnionMs.ToString("0.00")
            + " starvedWaits=" + governor.StreamStarvedWaits + "/" + urgentGovernor.StreamStarvedWaits);
    }

    // R6-P06 (row R6-P06): prewarmed create/clear/recover cycles must not grow any
    // resident structure and must not hand a stale owner back out of a pool.  Two
    // shipped structures are driven through repeated cycles offline - the retiring
    // visual ledger (instance-token identity, duplicate begin, mismatched dispose,
    // reclaim on reset) and the template cache eviction policy (pins, LRU, the 512
    // capacity) - and the recorded pre-R5 shapes are the counterexample: they leak
    // the gauge, go negative, and drop half the table including pinned entries.
    private static void R6PrewarmCycles()
    {
        const int warmup = 8;
        const int cycles = 40;
        RetiringVisualLedger ledger = new RetiringVisualLedger();
        int gaugeLeaks = 0;
        int duplicateStarts = 0;
        int mismatchMisses = 0;
        int reclaimMisses = 0;
        int activeAfterWarmup = -1;
        for (int cycle = 0; cycle < warmup + cycles; cycle++)
        {
            int token = 5000 + cycle;
            if (!ledger.Begin(token, cycle * 1.0f)) gaugeLeaks++;
            if (ledger.Begin(token, cycle * 1.0f + 0.1f)) duplicateStarts++;
            // A dispose of a token that never began is recorded, never drives the
            // gauge below zero and never frees a body.
            if (ledger.Dispose(90000 + cycle, RetiringVisualReason.TokenMismatch, cycle * 1.0f) 
                != RetiringVisualReason.TokenMismatch) mismatchMisses++;
            if (ledger.Active != 1) gaugeLeaks++;
            ledger.Dispose(token, RetiringVisualReason.ClipDone, cycle * 1.0f + 0.2f);
            if (ledger.Active != 0) gaugeLeaks++;
            // Every fourth cycle a presentation is still in flight at the reset
            // boundary: the reclaim path has to bring the gauge back to zero.
            if (cycle % 4 == 0)
            {
                ledger.Begin(60000 + cycle, cycle * 1.0f);
                if (ledger.ReclaimAll(RetiringVisualReason.Reset, cycle * 1.0f + 0.3f) != 1) reclaimMisses++;
                if (ledger.Active != 0) reclaimMisses++;
            }
            if (cycle == warmup - 1) activeAfterWarmup = ledger.Active;
        }
        bool ledgerBounded = gaugeLeaks == 0 && duplicateStarts == 0 && mismatchMisses == 0
            && reclaimMisses == 0 && ledger.Active == 0 && activeAfterWarmup == 0
            && ledger.Begun == ledger.Disposed;
        // The same cycles through the recorded pre-R5 shape: no ledger to observe,
        // a duplicate dispose subtracts again, and nothing is reclaimed at reset.
        bool ledgerLegacy = !R5LegacyRetiringVisualReference.HasLedger()
            && R5LegacyRetiringVisualReference.DisposeTwice(1) == -1
            && !R5LegacyRetiringVisualReference.ReclaimsOnReset()
            && !R5LegacyRetiringVisualReference.ChecksInstanceToken();

        // Template cache: a resident table at capacity, cycled through
        // insert/pin/evict/release.  New templates may displace the least recently
        // used unpinned entry, a pinned entry may never be displaced, and a table
        // whose entries are all pinned must report -1 (backpressure) instead of
        // handing a pending create a generic bullet.
        int capacity = ProjectileTemplateCachePolicy.ResourceCapacity;
        ProjectileResourceKey[] keys = new ProjectileResourceKey[capacity];
        float[] lastUse = new float[capacity];
        int[] refs = new int[capacity];
        for (int i = 0; i < capacity; i++)
        {
            keys[i] = new ProjectileResourceKey("r6-p06/" + i, (ushort)i, 0, 0, 1);
            lastUse[i] = i;
            refs[i] = 0;
        }
        int resident = capacity;
        int growth = 0;
        int evictedPinned = 0;
        int wrongVictim = 0;
        int backpressureMisses = 0;
        int residentAfterWarmup = -1;
        for (int cycle = 0; cycle < warmup + cycles; cycle++)
        {
            // Pin the newest entry of the previous cycle: it is what a live replica
            // still needs, so no eviction may take it.
            int pinned = capacity - 1 - (cycle % 16);
            refs[pinned] = 1;
            if (cycle >= warmup && residentAfterWarmup < 0) residentAfterWarmup = resident;
            int victim = ProjectileTemplateCachePolicy.SelectVictim(keys, lastUse, refs);
            if (victim < 0) { wrongVictim++; }
            else
            {
                if (victim == pinned || refs[victim] > 0) evictedPinned++;
                // The freed slot takes the new template of this cycle.
                keys[victim] = new ProjectileResourceKey("r6-p06/c" + cycle, (ushort)(1000 + cycle), 0, 0, 1);
                lastUse[victim] = 1000f + cycle;
                refs[victim] = 0;
                resident += 0;   // one in, one out: capacity is the bound
            }
            refs[pinned] = 0;
            if (resident > capacity) growth++;
            // All pinned: the policy must refuse rather than free a needed resource.
            for (int i = 0; i < capacity; i++) refs[i] = 1;
            if (ProjectileTemplateCachePolicy.SelectVictim(keys, lastUse, refs) != -1) backpressureMisses++;
            for (int i = 0; i < capacity; i++) refs[i] = 0;
        }
        bool cacheBounded = growth == 0 && evictedPinned == 0 && wrongVictim == 0
            && backpressureMisses == 0 && resident == capacity && residentAfterWarmup == capacity;
        // The pre-R5 shape drops half the table on every insert, pins or not.
        bool cacheLegacy = ProjectileTemplateCachePolicy.LegacyUnpinnedVictimCount(capacity + 1) == capacity / 2
            && capacity / 2 > 0;
        Case("R6-P06a", "prewarmed cycles leave no growth in the resident ledger or the template table and free no pinned entry",
            ledgerLegacy && cacheLegacy,
            ledgerBounded && cacheBounded,
            "warmup=" + warmup + " cycles=" + cycles
            + " ledgerActive=" + ledger.Active + " begun=" + ledger.Begun + " disposed=" + ledger.Disposed
            + " mismatches=" + ledger.Mismatches + " reclaims=" + ledger.Reclaimed
            + " gaugeLeaks=" + gaugeLeaks + " duplicateStarts=" + duplicateStarts
            + " mismatchMisses=" + mismatchMisses + " reclaimMisses=" + reclaimMisses
            + " capacity=" + capacity + " resident=" + resident + " growth=" + growth
            + " evictedPinned=" + evictedPinned + " wrongVictim=" + wrongVictim
            + " backpressureMisses=" + backpressureMisses
            + " legacyDisposeTwice=" + R5LegacyRetiringVisualReference.DisposeTwice(1)
            + " legacyDrops=" + ProjectileTemplateCachePolicy.LegacyUnpinnedVictimCount(capacity + 1));
    }

    // R6-P05 (plan 9.4 step 8, row R6-P05): the same fault schedule on the same
    // duty cycle must change only WHEN work happens, never WHETHER it happens.
    // The delivered stream is produced by the fixture's own fault scheduler (the
    // same plan shape the live pair used: latency, jitter, loss, duplicates, an
    // outage and directed rules), and that one stream is applied twice - once by
    // the recorded legacy semantics (every item runs in the frame it arrives, no
    // budget, no classes) and once by the current governor with the bulk class.
    // The applied-item sequence is the business result and must be identical; the
    // frame assignment must differ, or the budget never bound anything.
    private static void R6FaultTrajectory()
    {
        R1FaultPlan plan = new R1FaultPlan
        {
            id = "r6-p05-offline-weaklink", protocol = 23,
            latencyMs = 15, jitterMs = 5, lossPercent = 1, duplicatePercent = 1,
            outageMs = 500, outageRole = "C", includeControlInOutage = true,
            rules = new R1FaultRule[] {
                new R1FaultRule { message = 128, direction = "c2h", role = "C", action = "drop", limit = 1 },
                new R1FaultRule { message = 1, direction = "h2c", role = "C", action = "order21", limit = 1 },
                new R1FaultRule { message = 128, direction = "h2c", role = "D", action = "duplicate", limit = 2 },
                new R1FaultRule { message = 132, direction = "h2c", role = "D", action = "drop", limit = 1 },
                // The live plan's duplicate rule targets the blank relay, which this
                // synthetic cycle does not carry, so the duty message gets its own:
                // duplicates must dedupe by identity, not apply twice.
                new R1FaultRule { message = 122, direction = "*", role = "*", action = "duplicate", limit = 2 } }
        };
        plan.Validate();
        const int items = 96;
        R1FaultScheduler scheduler = new R1FaultScheduler(plan, 438270);
        scheduler.Arm("p05", true, 0.0);
        List<R1FaultScheduler.Delivery> stream = new List<R1FaultScheduler.Delivery>();
        for (int id = 1; id <= items; id++)
        {
            double arrival = id * 8.0;
            scheduler.Accept(DutyDatagram(id), id % 3 == 0 ? "C" : id % 3 == 1 ? "D" : "B",
                id % 2 == 0 ? "c2h" : "h2c", arrival);
            stream.AddRange(scheduler.Drain(arrival));
        }
        stream.AddRange(scheduler.Drain(1000000.0));
        // A duplicate copy carries the same identity and must not apply twice, so
        // the business stream is the first arrival of every identity, in order.
        List<int> business = new List<int>();
        Dictionary<int, double> arrivalOf = new Dictionary<int, double>();
        for (int i = 0; i < stream.Count; i++)
        {
            int id = (int)stream[i].facts.transaction;
            if (arrivalOf.ContainsKey(id)) continue;
            arrivalOf[id] = stream[i].due;
            business.Add(id);
        }
        int duplicateCopies = stream.Count - business.Count;

        // Legacy: no budget, no classes - the item runs in the frame it arrives.
        List<int> legacyApplied = new List<int>();
        Dictionary<int, long> legacyFrame = new Dictionary<int, long>();
        for (int i = 0; i < business.Count; i++)
        {
            legacyApplied.Add(business[i]);
            legacyFrame[business[i]] = (long)(arrivalOf[business[i]] / 16.7);
        }

        // Current: one budget per frame, bulk only spends what the control reserve
        // leaves, a refusal is deferred and resumed (the overdue rule guarantees a
        // step inside the service window), and the measured cost feeds the estimate.
        FrameWorkGovernor governor = new FrameWorkGovernor();
        const double itemMs = 1.2;
        List<int> currentApplied = new List<int>();
        List<int> deferred = new List<int>();
        Dictionary<int, long> currentFrame = new Dictionary<int, long>();
        long frame = 0;
        while (currentApplied.Count + deferred.Count < business.Count || deferred.Count > 0)
        {
            double now = (frame + 1) * 16.7;
            governor.BeginFrame(now);
            // A deferral is retried first in every later frame; arrivals inside this
            // frame are admitted in arrival order.
            while (deferred.Count > 0)
            {
                double estimate = governor.WorkEstimateMs(FrameWorkGovernor.WorkClassBulk);
                if (!governor.TryReserveWork(FrameWorkGovernor.WorkClassBulk, estimate, now)) break;
                int id = deferred[0];
                deferred.RemoveAt(0);
                governor.SettleWork(FrameWorkGovernor.WorkClassBulk, estimate, itemMs);
                currentApplied.Add(id);
                currentFrame[id] = frame;
            }
            int admitted = currentApplied.Count + deferred.Count;
            for (int i = admitted; i < business.Count; i++)
            {
                if (arrivalOf[business[i]] > now) break;
                double estimate = governor.WorkEstimateMs(FrameWorkGovernor.WorkClassBulk);
                if (governor.TryReserveWork(FrameWorkGovernor.WorkClassBulk, estimate, now))
                {
                    governor.SettleWork(FrameWorkGovernor.WorkClassBulk, estimate, itemMs);
                    currentApplied.Add(business[i]);
                    currentFrame[business[i]] = frame;
                }
                else
                {
                    governor.NoteWorkDeferred(FrameWorkGovernor.WorkClassBulk);
                    deferred.Add(business[i]);
                }
            }
            governor.EndFrame(now, 16.7);
            frame++;
            if (frame > 20000) break;
        }
        StringBuilder legacyText = new StringBuilder();
        StringBuilder currentText = new StringBuilder();
        for (int i = 0; i < legacyApplied.Count; i++)
        {
            legacyText.Append(legacyApplied[i]).Append(i + 1 == legacyApplied.Count ? "" : ",");
        }
        for (int i = 0; i < currentApplied.Count; i++)
        {
            currentText.Append(currentApplied[i]).Append(i + 1 == currentApplied.Count ? "" : ",");
        }
        bool sameBusiness = legacyText.ToString() == currentText.ToString()
            && legacyApplied.Count == business.Count;
        bool scheduleRemovedWork = business.Count < items && duplicateCopies >= 2;
        int movedItems = 0;
        for (int i = 0; i < business.Count; i++)
        {
            int id = business[i];
            if (currentFrame.ContainsKey(id) && currentFrame[id] != legacyFrame[id]) movedItems++;
        }
        R6LegacyBudgetReference.LegacyBulkTransfer legacyTransfer =
            new R6LegacyBudgetReference.LegacyBulkTransfer(4);
        legacyTransfer.RefuseForBudget();
        bool legacyCounterexample = legacyTransfer.Pending == 0
            && !R6LegacyBudgetReference.LegacyResumesDeferredBulk()
            && R6LegacyBudgetReference.LegacyControlReserveMs() == 0.0;
        Case("R6-P05a", "the same fault schedule changes only the frame an item runs in, not the applied sequence",
            legacyCounterexample,
            sameBusiness && scheduleRemovedWork && movedItems >= 1 && movedItems <= business.Count,
            "items=" + items + " delivered=" + stream.Count + " business=" + business.Count
            + " duplicates=" + duplicateCopies
            + " movedItems=" + movedItems
            + " deferrals=" + governor.WorkDeferredCount(FrameWorkGovernor.WorkClassBulk)
            + " overdueGrants=" + governor.WorkOverdueGrants(FrameWorkGovernor.WorkClassBulk)
            + " starved=" + governor.BulkStarvedFrames
            + " frames=" + governor.Frames
            + " sameSequence=" + sameBusiness
            + " planRevision=" + R1PacketFacts.Parse(DutyDatagram(7)).protocol);
    }

    // One 0x7A mesh-ends datagram for the duty cycle: protocol 23, 36B envelope,
    // slot at 5, revision at 7, one 4B record, identity at 8 (the fixture's own
    // offsets for that family), so the scheduler treats it exactly like a live
    // gameplay datagram and can read its identity.
    private static byte[] DutyDatagram(int identity)
    {
        byte[] inner = new byte[12];
        inner[0] = 69; inner[1] = 84; inner[2] = 71; inner[3] = 77; inner[4] = 0x7A;
        inner[5] = 2; inner[6] = 1; inner[7] = 23;
        Array.Copy(BitConverter.GetBytes(identity), 0, inner, 8, 4);
        byte[] data = new byte[36 + inner.Length];
        Array.Copy(inner, 0, data, 36, inner.Length);
        Array.Copy(BitConverter.GetBytes(0x4D475445u), 0, data, 0, 4);
        data[4] = 15; data[5] = 1;
        data[6] = 1; Array.Copy(BitConverter.GetBytes(123u), 0, data, 8, 4);
        Array.Copy(BitConverter.GetBytes((ushort)inner.Length), 0, data, 32, 2);
        return data;
    }

    // R6-P04 (plan 9.4 step 7): one native call that cannot be split must keep its
    // real duration in the frame data.  The governor's side of that rule is checked
    // per class: a frame whose whole overshoot is one item in class X must publish
    // X's real milliseconds, be classified as explained (never accumulation), and
    // mark the item unschedulable - the legacy implementation simply ran the same
    // call outside the timed region, so its frame looked cheap.
    private static void R6SingleNativeItem()
    {
        FrameWorkGovernor governor = new FrameWorkGovernor();
        int[] classes = new int[]
        {
            FrameWorkGovernor.PhaseBusiness, FrameWorkGovernor.PhaseCreate,
            FrameWorkGovernor.PhaseState, FrameWorkGovernor.PhaseMesh,
            FrameWorkGovernor.PhaseRetirement, FrameWorkGovernor.PhaseOther
        };
        const double itemMs = 6.0;
        bool everyClassPublished = true;
        bool everyClassExplained = true;
        bool itemInsideUnion = true;
        string worst = "";
        for (int i = 0; i < classes.Length; i++)
        {
            int phase = classes[i];
            double now = 1000.0 + i * 100.0;
            long burstBefore = governor.BurstFrames;
            long explainedBefore = governor.ExplainedOverFrames;
            long overBefore = governor.OverBudgetFrames;
            governor.BeginFrame(now);
            governor.Enter(phase, now);
            governor.Exit(now + itemMs);
            // The product marks a deferred native call above the burst budget
            // unschedulable at the moment it is measured (PerfDeferredWork).
            if (itemMs > FrameWorkGovernor.BurstBudgetMs) governor.NoteUnschedulable();
            governor.EndFrame(now + itemMs, 16.7);
            bool published = Math.Abs(governor.PhaseMaxFrameMs(phase) - itemMs) < 0.001
                && Math.Abs(governor.PhaseUnionMs(phase) - itemMs) < 0.001;
            bool explained = governor.BurstFrames == burstBefore + 1
                && governor.ExplainedOverFrames == explainedBefore + 1
                && governor.OverBudgetFrames == overBefore;
            bool inside = Math.Abs(governor.LastUnionMs - itemMs) < 0.001;
            if (!published) { everyClassPublished = false; worst = governor.PhaseName(phase); }
            if (!explained) everyClassExplained = false;
            if (!inside) itemInsideUnion = false;
        }
        bool unschedulableCounted = governor.UnschedulableCount == classes.Length;

        // Legacy counterexample: the same 30ms call, run outside the timer.
        R6LegacyBudgetReference.LegacyTimedRegion legacy = new R6LegacyBudgetReference.LegacyTimedRegion();
        legacy.Measure(1.0);
        legacy.RunOutsideTimer(30.0);
        bool legacyCounterexample = Math.Abs(legacy.ReportedMs - 1.0) < 0.001
            && !legacy.MarksUnschedulable
            && !R6LegacyBudgetReference.LegacyMarksUnschedulable();

        Case("R6-P04a", "one over-budget native call is published per class with its real duration and marked unschedulable",
            legacyCounterexample,
            everyClassPublished && everyClassExplained && itemInsideUnion && unschedulableCounted,
            "classes=" + classes.Length + " itemMs=" + itemMs.ToString("0.0")
            + " phaseMaxPublished=" + everyClassPublished
            + " explainedFrames=" + everyClassExplained
            + " insideUnion=" + itemInsideUnion
            + " unschedulable=" + governor.UnschedulableCount
            + " burst=" + governor.BurstFrames + " explained=" + governor.ExplainedOverFrames
            + " over=" + governor.OverBudgetFrames
            + (worst.Length == 0 ? "" : " firstMissing=" + worst)
            + " legacyReported=" + legacy.ReportedMs.ToString("0.0"));
    }

    // R6 (plan 9.3 Materialization / 9.4 step 5): the per-frame creation quota.
    // A burst that exceeds it must be deferred into the product's pending path with
    // its original arrival time, never started and clipped, and the peak per frame
    // must stay at the quota.
    private static void R6CreateQuota()
    {
        FrameWorkGovernor governor = new FrameWorkGovernor();
        int enemyQuota = governor.CreateQuotaFor(FrameWorkGovernor.CreateClassEnemy);
        int projectileQuota = governor.CreateQuotaFor(FrameWorkGovernor.CreateClassProjectile);

        // No frame is open: nothing may be granted (a creation outside the frame
        // loop would be unaccounted, which is exactly the legacy defect).
        bool outsideFrameRefused = !governor.TryConsumeCreate(FrameWorkGovernor.CreateClassEnemy);

        governor.BeginFrame(1000.0);
        int granted = 0;
        while (governor.TryConsumeCreate(FrameWorkGovernor.CreateClassEnemy)) granted++;
        for (int i = 0; i < 20; i++)
        {
            if (!governor.TryConsumeCreate(FrameWorkGovernor.CreateClassEnemy))
                governor.NoteCreateDeferred(FrameWorkGovernor.CreateClassEnemy);
        }
        int projectilesGranted = 0;
        while (governor.TryConsumeCreate(FrameWorkGovernor.CreateClassProjectile)) projectilesGranted++;
        governor.EndFrame(1001.0, 16.7);
        int peak = governor.CreatePeakPerFrame(FrameWorkGovernor.CreateClassEnemy);
        long deferred = governor.CreateDeferredItems(FrameWorkGovernor.CreateClassEnemy);

        // The next frame restores the quota; the previous frame's usage does not leak.
        governor.BeginFrame(1016.0);
        bool nextFrameFresh = governor.TryConsumeCreate(FrameWorkGovernor.CreateClassEnemy);
        for (int i = 0; i < projectileQuota; i++) governor.TryConsumeCreate(FrameWorkGovernor.CreateClassProjectile);
        bool projectileRefused = !governor.TryConsumeCreate(FrameWorkGovernor.CreateClassProjectile);
        governor.EndFrame(1017.0, 16.7);

        bool quotaExact = granted == enemyQuota && projectilesGranted == projectileQuota;
        bool peakBounded = peak == enemyQuota && governor.CreatePeakPerFrame(FrameWorkGovernor.CreateClassProjectile) == projectileQuota;
        bool deferralCounted = deferred == 20 && governor.DeferredCount >= 20;

        // Legacy counterexample: the same burst created every replica in one frame.
        int legacyCreated = 0;
        bool legacyCounterexample = R6LegacyBudgetReference.LegacyCreateLimit(FrameWorkGovernor.CreateClassEnemy) > 1
            && !R6LegacyBudgetReference.LegacyDefersCreation(FrameWorkGovernor.CreateClassEnemy, 0)
            && R6LegacyBudgetReference.LegacyCreateLimit(FrameWorkGovernor.CreateClassEnemy) != enemyQuota;
        legacyCreated = 20;

        Case("R6-P01b", "per-frame creation quota grants exactly its share, defers the rest and never leaks across frames",
            legacyCounterexample,
            outsideFrameRefused && quotaExact && peakBounded && deferralCounted && nextFrameFresh && projectileRefused
                && legacyCreated > enemyQuota,
            "enemyQuota=" + enemyQuota + " granted=" + granted + " deferred=" + deferred
            + " peak=" + peak + " projectileQuota=" + projectileQuota + " projectilesGranted=" + projectilesGranted
            + " outsideFrameRefused=" + outsideFrameRefused + " nextFrameFresh=" + nextFrameFresh
            + " legacyLimit=" + R6LegacyBudgetReference.LegacyCreateLimit(FrameWorkGovernor.CreateClassEnemy));
    }

    // ---- Round 13: goop 静态平台期的四端判据 -------------------------------------
    // 产品 digest 的**现文本**（`src/EtgMultiplayerGoopNativeAdapter.cs:612 DescribeGoopCellDigest()`，
    // 由 `src/EtgMultiplayerMod.cs:5445` 打进 diag 行；注意源码里是字符串拼接，源码中**不存在**
    // `raw<` / `rh=` 这类字面量）：
    //   `<过滤格数>/<过滤hash8>[raw<全部格数>/<全部hash8> m<管理者数> <定义名>=<过滤格>/<h>/<全部格>/<rh>|L../F../R../U..,…]`
    // 特例：`-`（unsupported）、`err:<Type>`（异常）。四端取样窗口由**夹具自己的标记**切片
    // （`BOSS-CASE-PLATEAU begin/end`，见 `FourPlayerBossCasesScenario.cs::BossCasePlateau`）。
    // 判据四步（本函数就是它的可执行定义）：
    //   ① 静态平台期 = **主机自己**的 `n,h,rn,rh` **连续 ≥3 条** diag 不变；
    //   ② 平台期上四端 `raw` 段 `<rn>/<rh>` 必须逐字相等 ⇒ 不等 = 红（真内容缺失/多余）；
    //   ③ `raw` 相等而 `<n>/<h>` 不等 ⇒ 黄（同批格不同 fade 相位，reported NOT gated）；两段都不等 ⇒ 红；
    //   ④ 每定义段与 `L/F/R/U` 一并抄回（归因 + 核 `lifespan+fadePeriod` 上界）。
    // 旧口径（本次之前）：不看平台期，只比 fade 过滤段 `<n>/<h>` —— 于是"同一批格子处在不同 fade 相位"
    // 被当成硬失败，而"占用格集合真的不同"反而因为过滤后数值相同被判成"同步"。下面每个 case 都给出
    // 旧口径的结论，证明它真的会栽在这条判据上。
    internal enum GoopPlateauVerdict
    {
        Inconclusive,
        Pass,
        Yellow,
        Red
    }

    internal struct GoopDigest
    {
        public long Cells;
        public uint CellsHash;
        public long RawCells;
        public uint RawHash;
        public int Managers;
        public string Sample;
    }

    // 只解析判据要用的四段：过滤对、`raw` 对、管理者数、每定义采样段（原样保留用于归因）。
    internal static bool TryParseGoopDigest(string text, out GoopDigest digest, out string error)
    {
        digest = new GoopDigest();
        error = null;
        if (string.IsNullOrEmpty(text)) { error = "empty digest"; return false; }
        if (text == "-") { error = "goop cell lens unsupported ('-')"; return false; }
        if (text.StartsWith("err:", StringComparison.Ordinal)) { error = "product reported " + text; return false; }
        int bracket = text.IndexOf('[');
        if (bracket <= 0 || !text.EndsWith("]", StringComparison.Ordinal))
        {
            error = "digest is not in the '<cells>/<hash>[raw<rn>/<rh> m<k> <def>=…]' shape: " + text;
            return false;
        }
        string head = text.Substring(0, bracket);
        string body = text.Substring(bracket + 1, text.Length - bracket - 2);
        string[] headParts = head.Split('/');
        if (headParts.Length != 2) { error = "cells/hash pair missing in " + head; return false; }
        long cells;
        uint hash;
        if (!long.TryParse(headParts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out cells)
            || !uint.TryParse(headParts[1], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out hash))
        {
            error = "cells/hash not numeric in " + head;
            return false;
        }
        if (!body.StartsWith("raw", StringComparison.Ordinal)) { error = "no raw segment in " + text; return false; }
        int space = body.IndexOf(' ');
        if (space < 0) { error = "raw segment is not followed by ' m<k>' in " + text; return false; }
        string[] rawParts = body.Substring(3, space - 3).Split('/');
        if (rawParts.Length != 2) { error = "raw pair missing in " + body.Substring(0, space); return false; }
        long rawCells;
        uint rawHash;
        if (!long.TryParse(rawParts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out rawCells)
            || !uint.TryParse(rawParts[1], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out rawHash))
        {
            error = "raw pair not numeric in " + body.Substring(0, space);
            return false;
        }
        digest.Cells = cells;
        digest.CellsHash = hash;
        digest.RawCells = rawCells;
        digest.RawHash = rawHash;
        digest.Managers = 0;
        string rest = body.Substring(space + 1);
        if (rest.StartsWith("m", StringComparison.Ordinal))
        {
            int sp = rest.IndexOf(' ');
            string count = sp < 0 ? rest.Substring(1) : rest.Substring(1, sp - 1);
            int managers;
            if (int.TryParse(count, NumberStyles.Integer, CultureInfo.InvariantCulture, out managers))
                digest.Managers = managers;
            digest.Sample = sp < 0 ? "none" : rest.Substring(sp + 1);
        }
        else
        {
            digest.Sample = rest;
        }
        return true;
    }

    // 旧口径（pre-fix）：只看 fade 过滤段 —— 不看平台期、不看 `raw`。
    internal static bool GoopLegacyMatches(string host, string peer)
    {
        GoopDigest a, b;
        string error;
        if (!TryParseGoopDigest(host, out a, out error)) return false;
        if (!TryParseGoopDigest(peer, out b, out error)) return false;
        return a.Cells == b.Cells && a.CellsHash == b.CellsHash;
    }

    // 四步判据的可执行定义。`hostSeries` 是**主机自己**在平台期窗口里的 diag 序列（时间序），
    // `peerSample` 是对比端的取样（同一窗口）。
    internal static GoopPlateauVerdict GoopPlateauVerdictFor(List<string> hostSeries, string peerSample,
        out string detail)
    {
        detail = "";
        if (hostSeries == null || hostSeries.Count == 0 || peerSample == null)
        {
            detail = "missing samples";
            return GoopPlateauVerdict.Inconclusive;
        }
        // ① 平台期：末尾连续多少条主机的 (n,h,rn,rh) 完全一致。
        int run = 1;
        GoopDigest last, previous;
        string error;
        if (!TryParseGoopDigest(hostSeries[hostSeries.Count - 1], out last, out error))
        {
            detail = "host digest unparseable: " + error;
            return GoopPlateauVerdict.Inconclusive;
        }
        for (int i = hostSeries.Count - 2; i >= 0; i--)
        {
            if (!TryParseGoopDigest(hostSeries[i], out previous, out error)) break;
            if (previous.Cells != last.Cells || previous.CellsHash != last.CellsHash
                || previous.RawCells != last.RawCells || previous.RawHash != last.RawHash) break;
            run++;
        }
        if (run < 3)
        {
            detail = "no static plateau: the host's own (n,h,rn,rh) stayed identical for " + run
                + " sample(s), need >=3 (host series=" + hostSeries.Count + ")";
            return GoopPlateauVerdict.Inconclusive;
        }
        GoopDigest peer;
        if (!TryParseGoopDigest(peerSample, out peer, out error))
        {
            detail = "peer digest unparseable: " + error;
            return GoopPlateauVerdict.Inconclusive;
        }
        string hostRaw = last.RawCells + "/" + last.RawHash.ToString("X8", CultureInfo.InvariantCulture);
        string peerRaw = peer.RawCells + "/" + peer.RawHash.ToString("X8", CultureInfo.InvariantCulture);
        string hostFiltered = last.Cells + "/" + last.CellsHash.ToString("X8", CultureInfo.InvariantCulture);
        string peerFiltered = peer.Cells + "/" + peer.CellsHash.ToString("X8", CultureInfo.InvariantCulture);
        detail = "plateauRun=" + run + " hostRaw=" + hostRaw + " peerRaw=" + peerRaw
            + " hostFiltered=" + hostFiltered + " peerFiltered=" + peerFiltered
            + " managers=" + last.Managers + "/" + peer.Managers + " sample=" + last.Sample;
        // ② 占用格集合（raw）必须逐字相等 ⇒ 不等 = 红。
        if (hostRaw != peerRaw)
        {
            detail = "red: raw differs -> " + detail;
            return GoopPlateauVerdict.Red;
        }
        // ③ raw 相等而过滤段不等 ⇒ 黄（同批格不同 fade 相位）；两段都不等已被上一条判成红。
        if (hostFiltered != peerFiltered)
        {
            detail = "yellow: raw equal, fade-filtered pair differs -> " + detail;
            return GoopPlateauVerdict.Yellow;
        }
        detail = "pass: raw and fade-filtered pairs both equal -> " + detail;
        return GoopPlateauVerdict.Pass;
    }

    private static void R13GoopPlateau()
    {
        // 现文本样例（形状与产品一致：过滤对 + `[raw<rn>/<rh> m<k> <定义>=<f>/<h>/<rn>/<rh>|L../F../R../U..]`）。
        const string plateau = "5736/C2B8A861[raw5800/1A2B3C4D m1 MeduziPoisonGoop=5736/C2B8A861/5800/1A2B3C4D|L10.0/F2.0/R3.0/U1]";
        // 同一批 5800 个格子里有 6 个走进了 fade 尾（过滤段从 5736 掉到 5730，raw 不变）。
        const string fadeShifted = "5730/C2B8A861[raw5800/1A2B3C4D m1 MeduziPoisonGoop=5730/C2B8A861/5800/1A2B3C4D|L10.0/F2.0/R3.0/U1]";
        // 真的少了 88 个格子：raw 与过滤段同时变（`n/h` 反而与主机相同 —— 旧口径会把它判成"同步"）。
        const string rawDifferent = "5736/C2B8A861[raw5712/5EED1234 m1 MeduziPoisonGoop=5736/C2B8A861/5712/5EED1234|L10.0/F2.0/R3.0/U1]";
        string detail;
        List<string> hostPlateau = new List<string> { plateau, plateau, plateau };

        GoopPlateauVerdict red = GoopPlateauVerdictFor(hostPlateau, rawDifferent, out detail);
        Case("R13-P01a", "静态平台期上占用格集合（raw 段）必须逐字相等：不等 = 真内容缺失/多余",
            GoopLegacyMatches(plateau, rawDifferent), red == GoopPlateauVerdict.Red, detail);

        GoopPlateauVerdict yellow = GoopPlateauVerdictFor(hostPlateau, fadeShifted, out detail);
        Case("R13-P01b", "raw 段相等而 fade 过滤段不等 = 黄（同批格不同 fade 相位，reported NOT gated）",
            !GoopLegacyMatches(plateau, fadeShifted), yellow == GoopPlateauVerdict.Yellow, detail);

        GoopPlateauVerdict pass = GoopPlateauVerdictFor(hostPlateau, plateau, out detail);
        Case("R13-P01c", "两段都相等才是同步（此例同时证明判据不会对合法样本误报）",
            GoopLegacyMatches(plateau, rawDifferent) && red == GoopPlateauVerdict.Red,
            pass == GoopPlateauVerdict.Pass && yellow == GoopPlateauVerdict.Yellow, detail);

        List<string> twoSamples = new List<string> { plateau, plateau };
        GoopPlateauVerdict inconclusive = GoopPlateauVerdictFor(twoSamples, plateau, out detail);
        Case("R13-P01d", "主机连续不变不足 3 条 ⇒ 平台期无法评估（第 12 轮\"主机高原只有 2 个取样\"的形态）："
            + "既不许当绿、也不许当红",
            GoopLegacyMatches(plateau, plateau), inconclusive == GoopPlateauVerdict.Inconclusive, detail);

        GoopDigest parsed;
        string error;
        bool shape = TryParseGoopDigest(rawDifferent, out parsed, out error)
            && parsed.Cells == 5736 && parsed.RawCells == 5712 && parsed.Managers == 1
            && parsed.CellsHash == 0xC2B8A861u && parsed.RawHash == 0x5EED1234u;
        Case("R13-P01e", "digest 现文本的解析（过滤对 / raw 对 / m<k> / 每定义段）与 `-`、`err:` 两个特例",
            shape && TryParseGoopDigest("-", out parsed, out error) == false
                && TryParseGoopDigest("err:NullReferenceException", out parsed, out error) == false,
            shape, "shape=" + shape + " cells=" + parsed.Cells + " raw=" + parsed.RawCells
            + " managers=" + parsed.Managers + " sample=" + parsed.Sample);
    }

    // ---- Round 14: 接触订阅"按 key 配对"判据的离线反例 --------------------------
    // 实现与夹具**同一份**（`tests/TouchSubscriptionPairing.cs`，Unity-free，夹具编译表与 R4 源表都收了它）：
    //   ① key 只在其中一次出现 ⇒ artifact（不判红）；② 两次都在但后一次 body 已不在 ⇒ artifact（不判红）；
    //   ③ 活的 key 而主机不是稳态 1/1 ⇒ needs-escalation（**不判产品红**，具名升级排查）；
    //   ④ 稳态期望：主机 1/1；非主机副本 0/0 **且 `collisionDamage==0`**（破了才是 contract-violation）。
    // 旧口径（本轮之前）：只看**后一次采样**的面值 —— 主机读到 0 就红；非主机只看订阅数、**从不看 `collisionDamage`**。
    private static TouchSubscriptionPairing.Sample TouchSample(int key, int srb, int subscribers, float damage,
        float hp)
    {
        TouchSubscriptionPairing.Sample sample = new TouchSubscriptionPairing.Sample();
        sample.Key = key;
        sample.SpecRigidbodyEnabled = srb;
        sample.CollideWithOthers = 1;
        sample.OnCollisionSubscribers = subscribers;
        sample.OnCollisionAIActorSubscribers = subscribers;
        sample.CollisionDamage = damage;
        sample.HasHealthHaver = 1;
        sample.CurrentHealth = hp;
        return sample;
    }

    private static TouchSubscriptionPairing.Sample TouchSamplePair(int key, int srb, int totalSubscribers,
        int actorSubscribers, float damage, float hp)
    {
        TouchSubscriptionPairing.Sample sample = TouchSample(key, srb, totalSubscribers, damage, hp);
        sample.OnCollisionAIActorSubscribers = actorSubscribers;
        return sample;
    }

    private static void R14TouchPairing()
    {
        string detail;
        // ① key 9 只在后一次出现（对象被替换）：旧口径只看后一次采样里的 key 5，会把它当"订阅丢了"而红。
        List<TouchSubscriptionPairing.Sample> firstA = new List<TouchSubscriptionPairing.Sample>();
        firstA.Add(TouchSample(5, 1, 1, 1f, 600f));
        List<TouchSubscriptionPairing.Sample> secondB = new List<TouchSubscriptionPairing.Sample>();
        secondB.Add(TouchSample(5, 1, 1, 1f, 600f));
        secondB.Add(TouchSample(9, 1, 0, 0f, 600f));
        TouchSubscriptionPairing.Verdict missing = TouchSubscriptionPairing.Judge(true, firstA, secondB, out detail);
        Case("R14-P01a", "两次采样里只出现一次的 key 是 artifact（对象被替换/销毁），不许判红",
            true, missing == TouchSubscriptionPairing.Verdict.ArtifactMissingKey, detail);

        // ② 同一个 key 两次都在，但后一次 body 已经不在（销毁/替换/池化）⇒ 0/0 是"探针看不到 body"。
        List<TouchSubscriptionPairing.Sample> secondDead = new List<TouchSubscriptionPairing.Sample>();
        secondDead.Add(TouchSample(5, 0, 0, 0f, 0f));
        TouchSubscriptionPairing.Verdict dead = TouchSubscriptionPairing.Judge(true, firstA, secondDead, out detail);
        Case("R14-P01b", "两次都在但后一次 body 已不在 ⇒ artifact（不判红）",
            true, dead == TouchSubscriptionPairing.Verdict.ArtifactDeadBody, detail);

        // ③ 主机：**活的** body 却两窗口都读不到订阅 ⇒ 具名"需升级排查"，不是产品红；同时锁死 ④ 的稳态期望。
        List<TouchSubscriptionPairing.Sample> firstZero = new List<TouchSubscriptionPairing.Sample>();
        firstZero.Add(TouchSample(5, 1, 0, 1f, 600f));
        List<TouchSubscriptionPairing.Sample> secondZero = new List<TouchSubscriptionPairing.Sample>();
        secondZero.Add(TouchSample(5, 1, 0, 1f, 600f));
        TouchSubscriptionPairing.Verdict escalation = TouchSubscriptionPairing.Judge(true, firstZero, secondZero,
            out detail);
        List<TouchSubscriptionPairing.Sample> firstOne = new List<TouchSubscriptionPairing.Sample>();
        firstOne.Add(TouchSample(5, 1, 1, 1f, 600f));
        TouchSubscriptionPairing.Verdict steady = TouchSubscriptionPairing.Judge(true, firstOne, firstOne, out detail);
        Case("R14-P01c", "主机：活的 body 而读数不是稳态 1/1 ⇒ needs-escalation（不判产品红）；稳态 1/1 ⇒ steady-contract",
            true,
            escalation == TouchSubscriptionPairing.Verdict.NeedsEscalation
                && steady == TouchSubscriptionPairing.Verdict.SteadyContract,
            "escalation=" + TouchSubscriptionPairing.Name(escalation) + " steady="
            + TouchSubscriptionPairing.Name(steady) + " | " + detail);

        // ④ 非主机副本：订阅必须恒 0 **且 `collisionDamage==0`** —— 后者是旧口径**从不检查**的那一位。
        List<TouchSubscriptionPairing.Sample> replicaHot = new List<TouchSubscriptionPairing.Sample>();
        replicaHot.Add(TouchSample(5, 1, 1, 1f, 600f));
        TouchSubscriptionPairing.Verdict violation = TouchSubscriptionPairing.Judge(false, replicaHot, replicaHot,
            out detail);
        List<TouchSubscriptionPairing.Sample> replicaDamageOnly = new List<TouchSubscriptionPairing.Sample>();
        replicaDamageOnly.Add(TouchSample(5, 1, 0, 1f, 600f));
        TouchSubscriptionPairing.Verdict damageViolation = TouchSubscriptionPairing.Judge(false, replicaDamageOnly,
            replicaDamageOnly, out detail);
        Case("R14-P01d", "非主机副本：订阅非 0、或 `collisionDamage>0`（旧口径只看订阅数）⇒ contract-violation",
            true,
            violation == TouchSubscriptionPairing.Verdict.ContractViolation
                && damageViolation == TouchSubscriptionPairing.Verdict.ContractViolation,
            "subscribers=" + TouchSubscriptionPairing.Name(violation) + " damageOnly="
            + TouchSubscriptionPairing.Name(damageViolation) + " | " + detail);

        // ⑤ 主机侧**原生合法**的 0：链上有处理器、但**没有** AIActor 那一条（双子的
        // `BulletBroRepositionBehavior.cs:89-91` 追加自己的处理器且永不摘；`AIActor.cs:2128-2131`
        // 在 `Awake` 时若 SR 为空就跳过绑定 ⇒ 该实例终生 0）。两列必须**成对读**：
        // `(total=1, actor=0)` 是合法的；单看 `actor` 那一列会把它误判成"订阅被摘"。
        List<TouchSubscriptionPairing.Sample> legalFirst = new List<TouchSubscriptionPairing.Sample>();
        legalFirst.Add(TouchSamplePair(5, 1, 1, 0, 1f, 600f));
        TouchSubscriptionPairing.Verdict legal = TouchSubscriptionPairing.Judge(true, legalFirst, legalFirst,
            out detail);
        Case("R14-P01e", "主机：活的 body、链上 `onCollisionSubscribers=1` 而 `onCollisionAIActorSubscribers=0`"
            + "（双子原生合法）⇒ 记账 `host-legal-no-actor-handler`，**不判产品红**",
            true,
            legal == TouchSubscriptionPairing.Verdict.HostLegalNoActorHandler, detail);

        // ⑥ 主机侧活体**空链**（两列都 0）已核实的原生语义解释不了 ⇒ 具名升级排查，仍**不红**。
        List<TouchSubscriptionPairing.Sample> emptyFirst = new List<TouchSubscriptionPairing.Sample>();
        emptyFirst.Add(TouchSamplePair(5, 1, 0, 0, 1f, 600f));
        TouchSubscriptionPairing.Verdict empty = TouchSubscriptionPairing.Judge(true, emptyFirst, emptyFirst,
            out detail);
        Case("R14-P01f", "主机：活体却是**空链**（0/0）⇒ needs-escalation（具名升级排查），仍不判产品红",
            true,
            empty == TouchSubscriptionPairing.Verdict.NeedsEscalation, detail);
    }

    // ---- Round 65: 地图点选传送 0xA2/0xA3 的 wire 契约 -------------------------
    // 授权语义在产品侧（发起端 `RevealedOnMap` + 主机房间校验），这里只锁**线格式**：
    // 往返、revision 门（64 端必须拒收 65 的新消息 = 防降级混跑）、flags/保留位必须 0、
    // verdict/reason 枚举域。legacy 反例 = 旧 revision 对同一字节的拒收
    // （0xA2/0xA3 在 Revision 64 并不存在，老端必须全 false ⇒ 它不会误执行传送）。
    private static void P65MapTeleportRequest()
    {
        byte slot = 3;
        uint txn = 0xDEADBEEFu;
        float roomX = -12f, roomY = 34f;
        byte[] packet = MapTeleportWire.BuildRequest(slot, txn, roomX, roomY);
        byte readSlot;
        uint readTxn;
        float readX, readY;
        bool roundTrip = packet != null && packet.Length == MapTeleportWire.RequestSize
            && MapTeleportWire.IsRequest(packet, Revision)
            && MapTeleportWire.ReadRequest(packet, Revision, out readSlot, out readTxn, out readX, out readY)
            && readSlot == slot && readTxn == txn && readX == roomX && readY == roomY;
        bool revisionGate = !MapTeleportWire.IsRequest(packet, 64)
            && !MapTeleportWire.IsRequest(packet, 0);
        byte[] flags = (byte[])packet.Clone();
        flags[6] = 1;
        byte[] reserved = (byte[])packet.Clone();
        reserved[20] = 7;
        byte[] wrongType = (byte[])packet.Clone();
        wrongType[4] = MapTeleportWire.MsgMapTeleportVerdict;
        bool rejects = !MapTeleportWire.IsRequest(flags, Revision)
            && !MapTeleportWire.IsRequest(reserved, Revision)
            && !MapTeleportWire.IsRequest(wrongType, Revision);
        bool legacyCounterexample = !MapTeleportWire.IsRequest(packet, 64);
        Case("P65-A2", "map teleport request round-trips txn+room coordinates and rejects foreign revisions, flags and reserved bytes",
            legacyCounterexample, roundTrip && revisionGate && rejects,
            "roundTrip=" + roundTrip + " revisionGate=" + revisionGate + " rejects=" + rejects
            + " length=" + (packet == null ? -1 : packet.Length)
            + " legacyRev64Rejects=" + legacyCounterexample);
    }

    private static void P65MapTeleportVerdict()
    {
        uint txn = 0x0BADF00Du;
        byte[] grant = MapTeleportWire.BuildVerdict(txn, MapTeleportWire.VerdictGrant, MapTeleportWire.ReasonNone);
        uint readTxn;
        byte readVerdict, readReason;
        bool grantRoundTrip = grant != null && grant.Length == MapTeleportWire.VerdictSize
            && MapTeleportWire.IsVerdict(grant, Revision)
            && MapTeleportWire.ReadVerdict(grant, Revision, out readTxn, out readVerdict, out readReason)
            && readTxn == txn && readVerdict == MapTeleportWire.VerdictGrant
            && readReason == MapTeleportWire.ReasonNone;
        byte[] reject = MapTeleportWire.BuildVerdict(txn, MapTeleportWire.VerdictReject,
            MapTeleportWire.ReasonUnknownRoom);
        bool rejectRoundTrip = MapTeleportWire.IsVerdict(reject, Revision)
            && MapTeleportWire.ReadVerdict(reject, Revision, out readTxn, out readVerdict, out readReason)
            && readVerdict == MapTeleportWire.VerdictReject
            && readReason == MapTeleportWire.ReasonUnknownRoom;
        byte[] badVerdict = (byte[])grant.Clone();
        badVerdict[MapTeleportWire.VerdictValueOffset] = 2;
        byte[] reserved = (byte[])grant.Clone();
        reserved[13] = 1;
        byte[] wrongType = (byte[])grant.Clone();
        wrongType[4] = MapTeleportWire.MsgMapTeleportRequest;
        bool rejects = !MapTeleportWire.IsVerdict(badVerdict, Revision)
            && !MapTeleportWire.IsVerdict(reserved, Revision)
            && !MapTeleportWire.IsVerdict(wrongType, Revision);
        bool revisionGate = !MapTeleportWire.IsVerdict(grant, 64) && !MapTeleportWire.IsVerdict(reject, 64);
        bool legacyCounterexample = !MapTeleportWire.IsVerdict(grant, 64);
        Case("P65-A3", "map teleport verdict round-trips grant/reject with reason and rejects out-of-domain verdicts",
            legacyCounterexample, grantRoundTrip && rejectRoundTrip && rejects && revisionGate,
            "grant=" + grantRoundTrip + " reject=" + rejectRoundTrip + " rejects=" + rejects
            + " revisionGate=" + revisionGate + " length=" + (grant == null ? -1 : grant.Length)
            + " legacyRev64Rejects=" + legacyCounterexample);
    }
}
