using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;

public static class R1FixtureContractTests
{
    private static int checks;
    private static int failures;
    private static StreamWriter log;

    public static int Run(string output, string assets)
    {
        checks = failures = 0;
        using (log = new StreamWriter(new FileStream(Path.Combine(output, "contracts.tsv"),
            FileMode.CreateNew, FileAccess.Write, FileShare.Read), new UTF8Encoding(false)))
        {
            log.WriteLine("check\tresult\tdetail");
            Section("events", EventTests);
            Section("parser", ParserTests);
            Section("revisions", RevisionTests);
            Section("faults", FaultTests);
            Section("oracles", OracleTests);
            Section("selection", SelectorTests);
            Section("udp-loopback", delegate { UdpTests(output); });
            Section("inputs-and-controller", delegate { R1InputContractTests.Run(output, assets, Check); });
            log.WriteLine("TOTAL\t" + (failures == 0 ? "PASS" : "FAIL") + "\t" + (checks - failures) + "/" + checks);
        }
        return failures;
    }
    private static void Section(string name, Action action)
    {
        try { action(); }
        catch (Exception e) { Check(false, name + " exception", e.ToString().Replace('\n', ' ').Replace('\r', ' ')); }
    }
    private static void Check(bool ok, string name, string detail)
    {
        checks++;
        if (!ok) failures++;
        log.WriteLine(name + "\t" + (ok ? "PASS" : "FAIL") + "\t" + detail);
    }
    private static void Reject(Action action, string name)
    {
        bool rejected = false;
        try { action(); } catch (ArgumentException) { rejected = true; } catch (InvalidOperationException) { rejected = true; }
        Check(rejected, name, "must reject");
    }
    private static void EventTests()
    {
        string[] roles = { "A", "B", "C", "D" };
        for (int slow = 0; slow < 4; slow++)
        {
            R1PhaseContract contract = new R1PhaseContract(roles);
            for (int i = 0; i < 4; i++) if (i != slow) contract.Prepared(roles[i], "wallet=" + i);
            Check(!contract.Advance(R1PhaseContract.Phase.AllReady), "R1-O02 slow Prepare " + roles[slow], "three cannot release four");
            contract.Prepared(roles[slow], "wallet=" + slow);
            Reject(delegate { contract.Prepared(roles[slow], "changed"); }, "immutable baseline " + roles[slow]);
            Check(contract.Advance(R1PhaseContract.Phase.AllReady), "all ready " + roles[slow], "four baselines");
            Check(!contract.Advance(R1PhaseContract.Phase.Observe), "Execute cannot be skipped", roles[slow]);
            Check(contract.Advance(R1PhaseContract.Phase.Execute), "Execute after AllReady", roles[slow]);
            R1EventJournal journal = new R1EventJournal(16);
            string key = R1Scope.Key("attempt1", "T06-03", slow, "silent", "B");
            journal.Observe(key, "native-blank", "B:txn7", "silent=true", 10);
            // This is the old event3 failure: a last-value baseline read after
            // execution can never observe a new value. The keyed event remains.
            uint current = 7, lateBaseline = 7;
            Check(current == lateBaseline, "R1-O01 old oracle misses executed event", "expected counterexample");
            Check(journal.Count(key, "native-blank") == 1, "R1-O01 keyed oracle retains event", roles[slow]);
            string next = R1Scope.Key("attempt1", "T06-03", slow, "silent", "C");
            Check(journal.Count(next, "native-blank") == 0, "unexecuted event cannot pass", roles[slow]);
            Check(contract.Advance(R1PhaseContract.Phase.Observe)
                && contract.Advance(R1PhaseContract.Phase.Quiesce)
                && contract.Advance(R1PhaseContract.Phase.Reset), "complete phase order", roles[slow]);
            Check(R1Scope.SlowRole(roles, slow, false) == roles[slow], "shared slow-role rotation", roles[slow]);
            Check(R1Scope.Marker(key, "Prepare", "A").IndexOf(".ok.ok", StringComparison.Ordinal) < 0,
                "single marker suffix", key);
        }
        Reject(delegate { new R1PhaseContract(new string[] { "A", "A" }); }, "duplicate roles");
        Reject(delegate { R1Scope.Key("../escape", "T01-01", 0, "x", "A"); }, "scope path traversal");
        R1EventJournal bounded = new R1EventJournal(2);
        for (int i = 0; i < 3; i++) bounded.Observe("e" + i, "event", "", "", i);
        Check(bounded.Snapshot().Length == 2 && bounded.Evicted == 1, "bounded journal reports eviction", "2/1");
    }
    public static byte[] Packet(int type, uint identity, bool wrapped)
    {
        int size = type == 0x80 || type == 1 ? 28 : type == 0x84 ? 16 : type == 0x41 ? 18
            : type == 0x42 ? 21 : type == 0x45 ? 42 : type == 0x49 ? 6 : type == 0x7A ? 12 : 24;
        byte[] inner = new byte[size];
        inner[0] = 69; inner[1] = 84; inner[2] = 71; inner[3] = 77; inner[4] = (byte)type;
        if (type >= 0x40 && type <= 0x49) inner[5] = 17;
        else if (size >= 8) { inner[5] = 1; inner[7] = 17; }
        int offset = type == 0x80 || type == 1 ? 24 : type >= 0x40 && type <= 0x45 ? 6 : 8;
        if (size >= offset + 4) Array.Copy(BitConverter.GetBytes(identity), 0, inner, offset, 4);
        if (type == 0x7A) inner[6] = 1;
        if (!wrapped) return inner;
        byte[] data = new byte[12 + size];
        Array.Copy(inner, data, 4); data[4] = 15;
        data[6] = 1; Array.Copy(BitConverter.GetBytes(123u), 0, data, 8, 4);
        Array.Copy(inner, 0, data, 12, size);
        return data;
    }
    // The same datagram in the 36B identity envelope the product has written
    // since protocol 18 (scope at 5, floor at 6, epoch at 8, inner at 36, inner
    // length at 32), with its own revision byte inside.  The byte layout follows
    // the product's builders: the blank/ACK/shot/mesh family keeps the slot at 5
    // and the revision at 7, the coin and goop families keep the revision at 5,
    // and the pose carries no revision byte at all.
    private static byte[] Packet(int type, uint identity, bool wrapped, int revision)
    {
        if (revision < 18) return Packet(type, identity, wrapped);
        // protocol 18 widened the pose to 32B (24 + the source tick at [28]) and protocol 24 to
        // 40B (32 + the weapon footer), so the pose width follows the revision under test; the
        // blank family was 28B up to protocol 28 and is 52B from 29 (R9: the request names the
        // initiator's blank-modification capabilities after the transaction id).  Protocol 46
        // (R10.3) widened the same weapon footer from 16B to 24B for the two body colours the
        // shooter is showing, which moves the pose to 56B from there on.
        int size = type == 1 ? (revision >= 46 ? 56 : revision >= 27 ? 48 : revision >= 25 ? 44 : revision >= 24 ? 40 : 32) : type == 0x80 ? (revision >= 29 ? 52 : 28) : type == 0x84 ? 16
            : type == 0x85 ? 40 : type == 0x49 ? 6 : type == 0x7A ? 12
            : type == 0x5B || type == 0x5E ? (revision >= 31 ? 28 : 24) : 24;
        byte[] inner = new byte[size];
        inner[0] = 69; inner[1] = 84; inner[2] = 71; inner[3] = 77; inner[4] = (byte)type;
        if (type == 0x49) inner[5] = (byte)revision;
        else if (size >= 8) { inner[5] = 2; if (type != 1) inner[7] = (byte)revision; }
        int offset = type == 0x80 || type == 1 ? 24 : type == 0x49 ? 6 : 8;
        if (type == 0x84) inner[6] = 1;
        if (type == 0x7A) inner[6] = 1;
        if (size >= offset + 4) Array.Copy(BitConverter.GetBytes(identity), 0, inner, offset, 4);
        byte[] data = new byte[36 + size];
        Array.Copy(inner, 0, data, 36, size);
        Array.Copy(BitConverter.GetBytes(0x4D475445u), 0, data, 0, 4);
        data[4] = 15; data[5] = 1;
        data[6] = 1; Array.Copy(BitConverter.GetBytes(123u), 0, data, 8, 4);
        Array.Copy(BitConverter.GetBytes((ushort)size), 0, data, 32, 2);
        return data;
    }
    // The revision range is a versioned input (R6-P05).  The plan's rules are
    // revision-independent, but the parser has to admit every revision the plan
    // will meet and refuse the ones it cannot decode: a datagram it refuses is
    // delivered "unaffected", which would make a directed rule a silent no-op.
    // F.49 / decision-ledger row 9: `-CaseSet implemented` is a selector of its own.  Its contract
    // is "RoomSet ∩ implemented, in one command" - the suite-level regression mode the repository
    // needed, because `all` pulled the drafts in and died on NOT_IMPLEMENTED while -AllowDraftCases
    // turned the same drafts into failures.  These cases pin that meaning through the real catalog
    // (tests/test_r1_contracts.ps1 compiles TestCaseCatalog.cs into this assembly).
    private static void SelectorTests()
    {
        List<TestCaseCatalog.CaseEntry> entries = TestCaseCatalog.All();
        int implemented = 0;
        foreach (TestCaseCatalog.CaseEntry entry in entries) if (entry.Implemented) implemented++;
        Check(implemented > 0, "the catalog holds implemented cases", implemented + "/" + entries.Count);
        Check(implemented < entries.Count, "the catalog still holds drafts the selector must filter out",
            implemented + "/" + entries.Count);

        TestCaseCatalog.CaseEntry[] selected = TestCaseCatalog.Select("all", "implemented", "groups", 4, false);
        bool onlyImplemented = true;
        foreach (TestCaseCatalog.CaseEntry entry in selected) if (!entry.Implemented) onlyImplemented = false;
        Check(onlyImplemented, "RoomSet all + CaseSet implemented selects only implemented cases",
            selected.Length + " cases");
        Check(selected.Length == implemented,
            "the implemented selector selects every implemented case and no draft",
            selected.Length + "/" + implemented);

        // The runner's live path passes requireImplemented=true, and its reset-policy rule only admits
        // a multi-case selection when every case can reset in the same room.  Both outcomes are legal
        // for the selector; what must never happen is a quiet subset, which is what a regression run
        // would report as complete.
        TestCaseCatalog.CaseEntry[] strict = null;
        string strictFailure = ExpectFailure(delegate
        {
            SelectStrictly("all", "implemented");
        });
        if (strictFailure == null) strict = SelectStrictly("all", "implemented");
        Check((strict != null && strict.Length == selected.Length)
            || (strictFailure != null && strictFailure.IndexOf("reset policy requires a fresh run", StringComparison.Ordinal) >= 0),
            "a live run either selects the same implemented set or refuses it by name, never a quiet subset",
            strict != null ? strict.Length + "/" + selected.Length : strictFailure);

        // A room-scoped call is the documented form (-RoomSet T10 -CaseSet implemented), so it must
        // equal that room's implemented subset rather than the whole catalog.
        string scope = selected[0].RoomId;
        TestCaseCatalog.CaseEntry[] roomSelected = TestCaseCatalog.Select(scope, "implemented", "groups", 4, false);
        int roomImplemented = 0;
        foreach (TestCaseCatalog.CaseEntry entry in entries)
            if (entry.Implemented && entry.RoomId == scope) roomImplemented++;
        Check(roomSelected.Length == roomImplemented && roomImplemented > 0,
            "a room-scoped implemented selection equals that room's implemented cases",
            scope + " " + roomSelected.Length + "/" + roomImplemented);

        // The selector never silently narrows, so combining it with case tokens is refused with a
        // message that says why (a quiet subset would make a regression run look complete).
        string combined = ExpectFailure(delegate
        {
            TestCaseCatalog.Select("all", "implemented,T10-01", "groups", 4, false);
        });
        Check(combined != null && combined.IndexOf("selector of its own", StringComparison.Ordinal) >= 0,
            "CaseSet implemented combined with case tokens is rejected by name", combined == null ? "no rejection" : combined);

        // A RoomSet whose rooms have no implemented case is an error, not an empty success: an empty
        // regression run that exits 0 is the failure mode this selector exists to prevent.
        string draftOnlyRoom = null;
        foreach (TestCaseCatalog.CaseEntry entry in entries)
        {
            if (entry.Implemented) continue;
            bool anyImplemented = false;
            foreach (TestCaseCatalog.CaseEntry peer in entries)
                if (peer.Implemented && peer.RoomId == entry.RoomId) anyImplemented = true;
            if (!anyImplemented) draftOnlyRoom = entry.RoomId;
        }
        if (draftOnlyRoom == null)
        {
            Check(true, "no draft-only room exists in this catalog, so the empty-selection guard is latent",
                "every room has at least one implemented case");
        }
        else
        {
            string empty = ExpectFailure(delegate
            {
                TestCaseCatalog.Select(draftOnlyRoom, "implemented", "groups", 4, false);
            });
            Check(empty != null && empty.IndexOf("IMPLEMENTED_EMPTY", StringComparison.Ordinal) >= 0,
                "a draft-only RoomSet fails as IMPLEMENTED_EMPTY instead of selecting nothing",
                draftOnlyRoom + " " + (empty == null ? "no rejection" : empty));
        }
    }

    // The live shape of the same call: four roles, drafts not allowed (`requireImplemented`).
    private static TestCaseCatalog.CaseEntry[] SelectStrictly(string roomSet, string caseSet)
    {
        return TestCaseCatalog.Select(roomSet, caseSet, "groups", 4, true);
    }

    // Runs `action` and returns the message of the exception it must throw (null when it threw none).
    private static string ExpectFailure(Action action)
    {
        try
        {
            action();
            return null;
        }
        catch (ArgumentException e) { return e.Message; }
        catch (InvalidOperationException e) { return e.Message; }
    }

    private static void RevisionTests()
    {
        R1FaultPlan p41 = new R1FaultPlan { id = "r9-p15", protocol = 41 };
        p41.Validate();
        R1FaultPlan p42 = new R1FaultPlan { id = "r10-p01", protocol = 42 };
        p42.Validate();
        R1FaultPlan p43 = new R1FaultPlan { id = "r11-p01", protocol = 43 };
        p43.Validate();
        R1FaultPlan p44 = new R1FaultPlan { id = "r12-p01", protocol = 44 };
        p44.Validate();
        R1FaultPlan p45 = new R1FaultPlan { id = "r13-p01", protocol = 45 };
        p45.Validate();
        R1FaultPlan p46 = new R1FaultPlan { id = "r14-p01", protocol = 46 };
        p46.Validate();
        R1FaultPlan p47 = new R1FaultPlan { id = "r14-p02", protocol = 47 };
        p47.Validate();
        R1FaultPlan p48 = new R1FaultPlan { id = "r14-p03", protocol = 48 };
        p48.Validate();
        R1FaultPlan p40 = new R1FaultPlan { id = "r9-p14", protocol = 40 };
        p40.Validate();
        R1FaultPlan p39 = new R1FaultPlan { id = "r9-p13", protocol = 39 };
        p39.Validate();
        R1FaultPlan p38 = new R1FaultPlan { id = "r9-p12", protocol = 38 };
        p38.Validate();
        R1FaultPlan p37 = new R1FaultPlan { id = "r9-p11", protocol = 37 };
        p37.Validate();
        R1FaultPlan p36 = new R1FaultPlan { id = "r9-p10", protocol = 36 };
        p36.Validate();
        R1FaultPlan p35 = new R1FaultPlan { id = "r9-p09", protocol = 35 };
        p35.Validate();
        R1FaultPlan p34 = new R1FaultPlan { id = "r9-p08", protocol = 34 };
        p34.Validate();
        R1FaultPlan p33 = new R1FaultPlan { id = "r9-p07", protocol = 33 };
        p33.Validate();
        R1FaultPlan p32 = new R1FaultPlan { id = "r9-p06", protocol = 32 };
        p32.Validate();
        R1FaultPlan p31 = new R1FaultPlan { id = "r9-p05", protocol = 31 };
        p31.Validate();
        R1FaultPlan p30 = new R1FaultPlan { id = "r9-p04", protocol = 30 };
        p30.Validate();
        R1FaultPlan p29 = new R1FaultPlan { id = "r9-p03", protocol = 29 };
        p29.Validate();
        // R12: the ceiling names the revision the candidate speaks.  It was 48 while the R1
        // baseline pinned it; a product at 64 made every coin fact parse fail the range check.
        Check(R1FaultPlan.MaxSupportedProtocol == 64 && R1PacketFacts.SupportedProtocol == 64,
            "plan and parser admit the revision under test", "19..64 -> "
            + R1FaultPlan.MinSupportedProtocol + ".." + R1FaultPlan.MaxSupportedProtocol);
        List<int> admittedRevisions = new List<int>();
        for (int revision = 19; revision <= 46; revision++) admittedRevisions.Add(revision);
        foreach (int revision in admittedRevisions)
        {
            R1FaultPlan admitted = new R1FaultPlan { id = "r" + revision, protocol = revision };
            admitted.Validate();
        }
        Check(true, "every revision between 19 and 46 is admitted", "no gap in the range");
        for (int revision = 47; revision <= R1FaultPlan.MaxSupportedProtocol; revision++)
        {
            R1FaultPlan admitted = new R1FaultPlan { id = "r" + revision, protocol = revision };
            admitted.Validate();
        }
        Check(true, "every revision up to the ceiling is admitted",
            "19.." + R1FaultPlan.MaxSupportedProtocol + " with no gap");
        // R9.2/R9.3: the active-item submission and its answer entered at protocol 30 (24B) and were
        // widened to 28B by protocol 31 for the profile byte.  A plan that names them for revision 29
        // has to be refused - the type did not exist there - while each admitted revision parses at
        // its own width, otherwise a directed rule against the one message whose loss spends a
        // client's item would be modelled against a shape no build ever sent.
        Check(!R1PacketFacts.Parse(Packet(0x5B, 443, true, 29)).parsed
            && R1PacketFacts.Parse(Packet(0x5B, 443, true, 30)).parsed
            && R1PacketFacts.Parse(Packet(0x5E, 443, true, 30)).parsed
            && R1PacketFacts.Parse(Packet(0x5B, 443, true, 31)).parsed
            && R1PacketFacts.Parse(Packet(0x5E, 443, true, 31)).parsed
            && R1PacketFacts.Parse(Packet(0x5B, 443, true, 34)).parsed
            && R1PacketFacts.Parse(Packet(0x5E, 443, true, 34)).parsed
            && R1PacketFacts.Parse(Packet(0x5B, 443, true, 35)).parsed
            && R1PacketFacts.Parse(Packet(0x5E, 443, true, 35)).parsed
            && R1PacketFacts.Parse(Packet(0x5B, 443, true, 36)).parsed
            && R1PacketFacts.Parse(Packet(0x5E, 443, true, 36)).parsed
            && R1PacketFacts.Parse(Packet(0x5B, 443, true, 37)).parsed
            && R1PacketFacts.Parse(Packet(0x5E, 443, true, 37)).parsed
            && R1PacketFacts.Parse(Packet(0x5B, 443, true, 38)).parsed
            && R1PacketFacts.Parse(Packet(0x5E, 443, true, 38)).parsed
            && R1PacketFacts.Parse(Packet(0x5B, 443, true, 39)).parsed
            && R1PacketFacts.Parse(Packet(0x5E, 443, true, 39)).parsed,
            "the active-item messages are refused at 29 and admitted at their own width from 30 on",
            "0x5B@29=" + (R1PacketFacts.Parse(Packet(0x5B, 443, true, 29)).parsed ? "parsed" : "refused")
            + " 0x5B@30=" + (R1PacketFacts.Parse(Packet(0x5B, 443, true, 30)).parsed ? "24B" : "refused")
            + " 0x5B@31=" + (R1PacketFacts.Parse(Packet(0x5B, 443, true, 31)).parsed ? "28B" : "refused")
            + " 0x5B@34=" + (R1PacketFacts.Parse(Packet(0x5B, 443, true, 34)).parsed ? "28B" : "refused")
            + " 0x5B@35=" + (R1PacketFacts.Parse(Packet(0x5B, 443, true, 35)).parsed ? "28B" : "refused")
            + " 0x5B@36=" + (R1PacketFacts.Parse(Packet(0x5B, 443, true, 36)).parsed ? "28B" : "refused")
            + " 0x5B@37=" + (R1PacketFacts.Parse(Packet(0x5B, 443, true, 37)).parsed ? "28B" : "refused")
            + " 0x5B@38=" + (R1PacketFacts.Parse(Packet(0x5B, 443, true, 38)).parsed ? "28B" : "refused")
            + " 0x5B@39=" + (R1PacketFacts.Parse(Packet(0x5B, 443, true, 39)).parsed ? "28B" : "refused")
            + " 0x5B@40=" + (R1PacketFacts.Parse(Packet(0x5B, 443, true, 40)).parsed ? "28B" : "refused")
            // R9.13: the damage-credit message is the same 28 bytes and exists only from protocol 40,
            // so a plan that names it for 39 is refused instead of being read as an unknown type.
            + " 0x5F@39=" + (R1PacketFacts.Parse(Packet(0x5F, 443, true, 39)).parsed ? "28B" : "refused")
            + " 0x5F@40=" + (R1PacketFacts.Parse(Packet(0x5F, 443, true, 40)).parsed ? "28B" : "refused")
            + " 0x5F@41=" + (R1PacketFacts.Parse(Packet(0x5F, 443, true, 41)).parsed ? "28B" : "refused")
            + " 0x1A@41=" + (R1PacketFacts.Parse(Packet(0x1A, 443, true, 41)).parsed ? "14B" : "refused")
            + " 0x1A@42=" + (R1PacketFacts.Parse(Packet(0x1A, 443, true, 42)).parsed ? "14B" : "refused")
            + " 0x1A@43=" + (R1PacketFacts.Parse(Packet(0x1A, 443, true, 43)).parsed ? "14B" : "refused")
            + " 0x1A@44=" + (R1PacketFacts.Parse(Packet(0x1A, 443, true, 44)).parsed ? "15B" : "refused")
            // R10.3 cause branch: protocol 45 adds the victim's status byte and the native variant byte
            // to the same record, so the same fixture entity is 17 bytes from 45 on.  Protocol 46 does
            // not touch the death descriptor at all (it widens the pose's weapon footer instead), so
            // the same entity stays 17B there - the width follows the datagram's own revision rather
            // than the newest product's, which is what keeps an older plan measurable.
            + " 0x1A@45=" + (R1PacketFacts.Parse(Packet(0x1A, 443, true, 45)).parsed ? "17B" : "refused")
            + " 0x1A@46=" + (R1PacketFacts.Parse(Packet(0x1A, 443, true, 46)).parsed ? "17B" : "refused")
            // R10.3 explosion row: protocol 47 only gives an unused flag bit a meaning, so the same
            // entity stays 17B there - the width follows the record, not the newest product.
            + " 0x1A@47=" + (R1PacketFacts.Parse(Packet(0x1A, 443, true, 47)).parsed ? "17B" : "refused")
            + " error=" + R1PacketFacts.Parse(Packet(0x5B, 443, true, 31)).error);
        // R8.2 (plan 11.3): the pose carries no revision byte, so the fixture derives its width
        // from the interior length the envelope declares.  The counterexample is the old rule:
        // it read every wrapped pose as 32B, so a protocol-24 pose (40B, weapon footer) was
        // either refused - turning a directed pose rule into a silent no-op - or, worse, a
        // 32B pose was accepted as if the footer had been there.
        R1PacketFacts pose27 = R1PacketFacts.Parse(Packet(0x01, 4321, true, 27));
        R1PacketFacts pose25 = R1PacketFacts.Parse(Packet(0x01, 4321, true, 25));
        R1PacketFacts pose24 = R1PacketFacts.Parse(Packet(0x01, 4321, true, 24));
        R1PacketFacts pose23 = R1PacketFacts.Parse(Packet(0x01, 4321, true, 23));
        // R10.3: protocol 46 widens the footer the pose carries (the shooter's two body colours), so
        // the current product's pose is 56B.  The parser has to admit that width too, otherwise every
        // directed pose rule on the revision under test would be refused as "length/01" and pass
        // through unaffected - a silent no-op.
        R1PacketFacts pose46 = R1PacketFacts.Parse(Packet(0x01, 4321, true, 46));
        byte[] shortPose = Packet(0x01, 4321, true, 23);
        Array.Resize(ref shortPose, shortPose.Length - 8);
        Check(pose46.parsed && pose27.parsed && pose25.parsed && pose24.parsed && pose23.parsed
            && !R1PacketFacts.Parse(shortPose).parsed,
            "a wrapped pose is read at the width its envelope declares, and an unknown width is refused",
            "v46=" + (pose46.parsed ? "56B" : pose46.error)
            + " v27=" + (pose27.parsed ? "48B" : pose27.error) + " v25=" + (pose25.parsed ? "44B" : pose25.error) + " v24=" + (pose24.parsed ? "40B" : pose24.error)
            + " v23=" + (pose23.parsed ? "32B" : pose23.error)
            + " truncated=" + R1PacketFacts.Parse(shortPose).error);
        Reject(delegate { new R1FaultPlan { id = "future",
            protocol = R1FaultPlan.MaxSupportedProtocol + 1 }.Validate(); }, "plan for an unknown revision");
        Reject(delegate { new R1FaultPlan { id = "startup-recovery",
            protocol = R1FaultPlan.MinSupportedProtocol - 1 }.Validate(); }, "plan below the recorded layout");
        foreach (int type in new int[] { 0x01, 0x80, 0x84, 0x85, 0x49, 0x7A })
        {
            R1PacketFacts f = R1PacketFacts.Parse(Packet(type, 4321, true, 28));
            // The pose carries no revision byte at all, so the fixture decodes it
            // with the 18+ layout and reports the envelope's own shape; every other
            // family here names its revision and must report it.
            bool namesRevision = type != 0x01;
            Check(f.parsed && f.message == type && f.wrapped
                && f.protocol == (namesRevision ? 28 : 18),
                "protocol 28 " + type.ToString("X2") + " decodes",
                f.error + " proto=" + f.protocol + " parsed=" + f.parsed + " wrapped=" + f.wrapped);
        }
        R1PacketFacts relay = R1PacketFacts.Parse(Packet(0x80, 77, true, 23));
        Check(relay.slot == 2 && relay.transaction == 77 && relay.hasIdentity,
            "the relay's authoring slot is read from byte 5, not as a revision",
            "slot=" + relay.slot + " txn=" + relay.transaction);
        R1PacketFacts ack = R1PacketFacts.Parse(Packet(0x84, 88, true, 23));
        Check(ack.parsed && ack.transaction == 88 && ack.slot == 2, "protocol 23 blank ACK decodes",
            "txn=" + ack.transaction);
        R1PacketFacts future = R1PacketFacts.Parse(Packet(0x80, 77, true, R1FaultPlan.MaxSupportedProtocol + 1));
        Check(!future.parsed && future.error.StartsWith("protocol/", StringComparison.Ordinal),
            "an unknown revision is refused instead of decoded as 18", future.error);
        byte[] mixed = Packet(0x80, 77, true, 23);
        mixed[36 + 7] = 17;
        Check(!R1PacketFacts.Parse(mixed).parsed,
            "a 36B envelope with a protocol-17 blank is refused", "the envelope shape and revision must agree");
        byte[] blank18 = Packet(0x80, 42, true);
        blank18[12 + 7] = 23;
        Check(!R1PacketFacts.Parse(blank18).parsed,
            "a protocol-17 envelope with a protocol-23 blank is refused", "the frozen refusal still holds");
        // Directed rules only ever see datagrams the parser admitted, so the same
        // plan must drop the protocol-23 blank and pass the refused one through:
        // that difference is what the live evidence counts as real drops.
        R1FaultScheduler scheduler = new R1FaultScheduler(new R1FaultPlan { id = "p05-direct", protocol = 23,
            rules = new R1FaultRule[] { new R1FaultRule {
                message = 0x80, action = "drop", direction = "c2h", role = "C" } } }, 438270);
        scheduler.Arm("p05", true, 0);
        scheduler.Accept(Packet(0x80, 1, true, 23), "C", "c2h", 0);
        scheduler.Accept(Packet(0x80, 2, true, R1FaultPlan.MaxSupportedProtocol + 1), "C", "c2h", 1);
        Check(scheduler.Drops == 1 && scheduler.Drain(50).Count == 1,
            "the directed drop fires on the admitted protocol-23 blank only",
            "drops=" + scheduler.Drops);
        R1FaultScheduler swapped = new R1FaultScheduler(new R1FaultPlan { id = "p05-order", protocol = 23,
            rules = new R1FaultRule[] { new R1FaultRule { message = 0x80, action = "order21" } } }, 3);
        swapped.Arm("p05-order", true, 0);
        swapped.Accept(Packet(0x80, 1, true, 23), "C", "c2h", 0);
        swapped.Accept(Packet(0x80, 2, true, 23), "C", "c2h", 1);
        string order = "";
        foreach (R1FaultScheduler.Delivery item in swapped.Drain(100)) order += item.facts.transaction;
        Check(order == "21" && swapped.ExplicitWindows == 1, "protocol-23 reorder window", order);
    }
    private static void ParserTests()
    {
        foreach (int type in new int[] { 1, 0x80, 0x84, 0x41, 0x42, 0x45, 0x7A })
            foreach (bool wrapped in new bool[] { false, true })
            {
                byte[] data = Packet(type, 98765, wrapped);
                R1PacketFacts f = R1PacketFacts.Parse(data);
                Check(f.parsed && f.message == type && f.transaction == 98765 && f.wrapped == wrapped,
                    "v17 identity " + type.ToString("X2") + "/" + wrapped, f.error);
                byte[] shortPacket = new byte[data.Length - 1];
                Array.Copy(data, shortPacket, shortPacket.Length);
                Check(!R1PacketFacts.Parse(shortPacket).parsed, "truncation " + type + "/" + wrapped, "rejected");
            }
        Check(R1PacketFacts.Parse(Packet(0x49, 0, true)).parsed, "6B Goop request parses independently", "product acceptance is not assumed");
        byte[] blank = Packet(0x80, 42, true);
        Array.Copy(BitConverter.GetBytes(99.5f), 0, blank, 20, 4);
        Check(R1PacketFacts.Parse(blank).transaction == 42, "Blank centre is not transaction", "offset=12+24");
        blank[19] = 18;
        Check(!R1PacketFacts.Parse(blank).parsed, "wrong wire revision", "v18 is not v17");
        for (int length = 0; length < 18; length++)
            Check(!R1PacketFacts.Parse(new byte[length]).parsed, "short garbage " + length, "no exception");
    }
    private static string DeterministicTrace(R1FaultPlan plan, int seed)
    {
        R1FaultScheduler scheduler = new R1FaultScheduler(plan, seed);
        StringBuilder trace = new StringBuilder();
        scheduler.Trace = delegate(R1FaultScheduler.Delivery d, string action)
        {
            if (action == "scheduled" || action == "dropped")
                trace.Append(d.streamOrdinal).Append(':').Append(action).Append(':')
                    .Append(d.due.ToString("F1", CultureInfo.InvariantCulture)).Append(';');
        };
        scheduler.Arm("case", true, 0);
        for (int i = 1; i <= 400; i++)
        {
            scheduler.Accept(Packet(1, (uint)i, false), "B", "c2h", i * 5);
            scheduler.Drain(i * 5);
        }
        scheduler.Drain(10000);
        Check(scheduler.PendingCount == 0 && scheduler.Drops > 0 && scheduler.Duplicates > 0,
            "seeded coverage " + plan.id, "drop=" + scheduler.Drops + " duplicate=" + scheduler.Duplicates);
        return trace.ToString();
    }
    private static void FaultTests()
    {
        foreach (int latency in new int[] { 80, 150 })
        {
            R1FaultPlan p = new R1FaultPlan { id = "latency" + latency, latencyMs = latency,
                jitterMs = latency == 80 ? 20 : 50, lossPercent = latency == 80 ? 3 : 10, duplicatePercent = 5 };
            string first = DeterministicTrace(p, 438270);
            Check(first == DeterministicTrace(p, 438270) && first == DeterministicTrace(p, 438270),
                "three identical seeded schedules " + latency, "same inputs/clock; not three Unity runs");
        }
        foreach (string order in new string[] { "order21", "order132" })
        {
            R1FaultScheduler s = new R1FaultScheduler(new R1FaultPlan {
                rules = new R1FaultRule[] { new R1FaultRule { message = 0x80, action = order } } }, 3);
            s.Arm("order", true, 0);
            int n = order == "order21" ? 2 : 3;
            for (int i = 1; i <= n; i++) s.Accept(Packet(0x80, (uint)i, true), "B", "c2h", i);
            List<R1FaultScheduler.Delivery> output = s.Drain(100);
            string ids = "";
            foreach (R1FaultScheduler.Delivery d in output) ids += d.facts.transaction;
            Check(ids == (n == 2 ? "21" : "132") && s.ExplicitWindows == 1,
                "explicit " + order, ids);
        }
        R1FaultScheduler drop = new R1FaultScheduler(new R1FaultPlan { rules = new R1FaultRule[] {
            new R1FaultRule { message = 0x80, action = "drop", direction = "c2h", role = "B" },
            new R1FaultRule { message = 0x84, action = "drop", direction = "h2c", role = "B" },
            new R1FaultRule { message = 0x7A, action = "drop", direction = "h2c", role = "B" } } }, 7);
        drop.Arm("firsts", true, 0);
        foreach (int type in new int[] { 0x80, 0x84, 0x7A })
        {
            string direction = type == 0x80 ? "c2h" : "h2c";
            drop.Accept(Packet(type, 1, true), "B", direction, 0);
            drop.Accept(Packet(type, 1, true), "B", direction, 1);
        }
        Check(drop.Drops == 3 && drop.Drain(10).Count == 3, "first request/ACK/terminal only", "retries delivered");
        foreach (int duration in new int[] { 500, 2000 })
        {
            R1FaultScheduler outage = new R1FaultScheduler(new R1FaultPlan { outageMs = duration }, 3);
            outage.Arm("outage", true, 100);
            outage.Accept(Packet(1, 1, false), "B", "c2h", 100 + duration - 1);
            outage.Accept(Packet(1, 2, false), "B", "c2h", 100 + duration);
            outage.Accept(Packet(2, 0, false), "C", "c2h", 100);
            Check(outage.Drops == 1 && outage.Drain(100 + duration).Count == 2, "outage exact boundary " + duration, "C unaffected");
        }
        R1FaultScheduler held = new R1FaultScheduler(new R1FaultPlan { rules = new R1FaultRule[] {
            new R1FaultRule { message = 0x80, action = "order132" } } }, 1);
        held.Arm("old", true, 0);
        held.Accept(Packet(0x80, 1, true), "B", "c2h", 0);
        Reject(delegate { held.Arm("next", true, 1); }, "pending case cannot be rearmed");
        held.Cancel(); held.Arm("next", true, 2);
        Check(held.Drain(10000).Count == 0 && held.Cancelled == 1, "reset cannot deliver old packets", "old held input cancelled");
        Reject(delegate { new R1FaultPlan { latencyMs = 10, jitterMs = 20 }.Validate(); }, "negative jitter delay");
    }
    private static void OracleTests()
    {
        R1BodyFacts body = new R1BodyFacts { exactBody = true, active = true, rendererEnabled = true,
            materialPresent = true, texturePresent = true, validSprite = true, vertices = 4, alpha = 1 };
        Check(body.Visible, "native body positive", "all independent fields");
        body.exactBody = false;
        Check(!body.Visible, "R1-O03 shadow-only rejected", "rendered mesh is not a body");
        body.exactBody = true; body.vertices = 3;
        Check(!body.Visible, "R1-O03 triangle rejected", "vertices=3");
        Check(!R1Outcome.NativeClear(true, true, false, true, true), "live enemy prevents clear", "");
        Check(!R1Outcome.NativeClear(true, true, true, false, true), "sealed door prevents clear", "");
        Check(!R1Outcome.NativeDescent(1, 2, false, true, true), "warp cannot count as elevator", "");
        Check(R1Outcome.Product(0, 0) == "NOT_RUN", "no assertions is not PASS", "");
        Check(R1Outcome.Product(10, 1) == "FAIL", "product defect remains FAIL", "");
        Check(!R1Outcome.RetryInfrastructure("PRODUCT_FAIL", 1)
            && R1Outcome.RetryInfrastructure("STARTUP_TIMEOUT role=B", 1)
            && !R1Outcome.RetryInfrastructure("STARTUP_TIMEOUT role=B", 2),
            "R1-O05 bounded startup-only retry", "");
    }
    private static void UdpTests(string output)
    {
        using (UdpClient host = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0)))
        using (UdpClient client = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0)))
        {
            host.Client.ReceiveTimeout = client.Client.ReceiveTimeout = 3000;
            int hp = ((IPEndPoint)host.Client.LocalEndPoint).Port;
            int cp = ((IPEndPoint)client.Client.LocalEndPoint).Port;
            R1FaultPlan plan = new R1FaultPlan { rules = new R1FaultRule[] {
                new R1FaultRule { message = 0x80, action = "order132", direction = "c2h", role = "B" },
                new R1FaultRule { message = 0x84, action = "drop", direction = "h2c", role = "B" } } };
            using (R1UdpFaultProxy proxy = new R1UdpFaultProxy("B", 0, 0, hp, cp, plan, 438270, output))
            {
                proxy.Arm("offline-loopback", true);
                IPEndPoint front = new IPEndPoint(IPAddress.Loopback, proxy.ListenPort);
                for (uint id = 1; id <= 3; id++)
                {
                    byte[] packet = Packet(0x80, id, true); client.Send(packet, packet.Length, front);
                }
                string actual = "";
                IPEndPoint remote = null;
                for (int i = 0; i < 3; i++) actual += R1PacketFacts.Parse(host.Receive(ref remote)).transaction;
                Check(actual == "132", "R1-O06 actual UDP delivery 1-3-2", actual);
                byte[] ack = Packet(0x84, 3, true);
                host.Send(ack, ack.Length, remote); host.Send(ack, ack.Length, remote);
                IPEndPoint from = null;
                Check(R1PacketFacts.Parse(client.Receive(ref from)).transaction == 3,
                    "actual UDP first ACK lost and retry delivered", "txn=3");
                Thread.Sleep(25);
                Check(proxy.Failure == "" && proxy.Drops == 1 && proxy.Delivered == 4,
                    "UDP trace counts actual sends", "sent=" + proxy.Delivered + " dropped=" + proxy.Drops);
                proxy.Quiesce();
                Check(proxy.Pending == 0, "UDP quiescence", "queue empty");
            }
        }
    }
}
