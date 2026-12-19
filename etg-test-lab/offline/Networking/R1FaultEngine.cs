using System;
using System.Collections.Generic;
using System.Security.Cryptography;

// Shared by the UDP proxy and offline tests; no Unity or product writes.
[Serializable]
public sealed class R1FaultPlan
{
    public int schemaVersion = 1;
    public int protocol = 17;
    public string scope = "gameplay";
    public string id = "clean";
    public int latencyMs;
    public int jitterMs;
    public int lossPercent;
    public int duplicatePercent;
    public int outageMs;
    public string outageRole = "B";
    public bool includeControlInOutage = true;
    public R1FaultRule[] rules = new R1FaultRule[0];

    // The plan is a versioned input: its rules select a message by id, a
    // direction, a role and an action, none of which changed across revisions
    // 17..23, but the revision it was authored against is recorded and must be
    // one this fixture can decode - an unknown revision is still refused rather
    // than silently applied to a layout the author never saw.
    //
    // 19 -> 23 (R6-P05): revisions 20..23 added message ids (snapshot 0x10,
    // enemy request 0x14, catalog 0x16/0x17, goop baseline 0x4C..0x4F/0x86) and
    // changed what a blank relay's byte 5 means, but every layout this fixture
    // decodes is unchanged.  The 36B identity envelope has the same shape since
    // 18; a blank datagram is still 28B with the revision at 7 and the
    // transaction at 24, and the relay only reinterprets byte 5 (sender slot ->
    // authoring slot), which is the field the fixture already reads as slot; a
    // blank ACK is still 16B (revision at 7, transaction at 8); the coin reshape
    // is the >=19 branch that already follows the datagram's own revision.  Ids
    // the fixture does not know fall through to the minimum-length path, so a
    // protocol-23 datagram decodes while an unknown revision (24) is still
    // refused by the version check.  The live evidence is what proves this for
    // real traffic: the proxy only applies faults to datagrams it parsed, so a
    // vacuous parse shows up as zero directed drops, not as a silent pass.
    public const int MinSupportedProtocol = 17;
    // 28 adds one client->host message type (0x5A, the drop retract) and moves the
    // revision with it.  No layout the fixture decodes changed: the pose, blank, coin and
    // pickup families keep their shapes, and a type the fixture does not know falls through
    // to its minimum-length path, so the fault rules stay revision-independent here too.
    // 30 (R9.2) adds the first active-item profile's two 24B types (0x5B submission, 0x5E
    // answer).  They are modelled explicitly rather than left to the minimum-length path:
    // the submission is the one message whose loss silently spends a client's item, so a
    // directed rule against it has to be able to name a well-formed datagram.
    // 31 (R9.3) widens that pair to 28B for the profile byte, so its width follows the
    // datagram's own revision here instead of being pinned to one layout.
    // 32 (R9.4) adds a profile value inside that same 28B pair (control/time-stop); no layout
    // the fixture decodes changed, but the admitted upper bound moves with the product.
    // 33 (R9.5) adds the shield profile the same way.
    // 46 (R10.3) widens the weapon footer the pose carries from 16B to 24B (the shooter's own
    // override stack *and* the flat colour native fire uses), so a receiver can be given the status
    // look the shooter is showing.  The pose family is the one layout that moved: its interior is
    // 56B from 46 on, and the parser below admits that width explicitly rather than trusting the
    // envelope.
    // 47 (R10.3) adds the explosion fact to the terminal death descriptor's flag byte (the layout does
    // not move: the 0x1A record keeps its 9 bytes per entity from 45 on).
        // R12 (plan 15.3): the admitted range is moved to the revision the candidate actually
        // speaks.  It sat at 48 because the R1 baseline contract pinned it there; a product at
        // 64 then failed every coin fact parse (0x42/0x45 read their revision at byte 5), which
        // silently turned the T05-02 ledger capture into a deadline instead of a decode.  The
        // ceiling still refuses an unknown *future* layout - it just names today's revision.
        public const int MaxSupportedProtocol = 64;

    public void Validate()
    {
        bool datagram = scope == "datagram";
        if (schemaVersion != 1 || (scope != "gameplay" && !datagram)
            || (datagram ? protocol != 0 : protocol < MinSupportedProtocol || protocol > MaxSupportedProtocol)
            || string.IsNullOrEmpty(id))
            throw new ArgumentException("Fault plan requires schema 1, protocol "
                + MinSupportedProtocol + ".." + MaxSupportedProtocol
                + " for gameplay or protocol 0 for datagram scope, and id");
        if (latencyMs < 0 || jitterMs < 0 || latencyMs < jitterMs || latencyMs > 1000
            || lossPercent < 0 || lossPercent > 100 || duplicatePercent < 0 || duplicatePercent > 100
            || outageMs < 0 || outageMs > 12000 || !ValidRole(outageRole))
            throw new ArgumentException("Fault plan range/role");
        if (rules == null) throw new ArgumentException("Fault rules must be an array");
        if (datagram && (rules.Length != 0 || !includeControlInOutage))
            throw new ArgumentException("Datagram scope cannot select messages or exclude control traffic");
        foreach (R1FaultRule rule in rules)
        {
            if (rule == null || rule.message < 0 || rule.message > 255 || rule.limit < 1 || rule.limit > 1000
                || !ValidRole(rule.role) || (rule.direction != "*" && rule.direction != "c2h" && rule.direction != "h2c")
                || (rule.action != "drop" && rule.action != "duplicate" && rule.action != "delay"
                    && rule.action != "order21" && rule.action != "order132")
                || (rule.action == "delay" && (rule.delayMs < 1 || rule.delayMs > 12000)))
                throw new ArgumentException("Unknown fault rule or selector");
        }
    }

    private static bool ValidRole(string role)
    { return role == "*" || role == "B" || role == "C" || role == "D"; }
}

[Serializable]
public sealed class R1FaultRule
{
    public int message;
    public string direction = "*";
    public string role = "*";
    public string action;
    public int limit = 1;
    // R10.3: a single message type can be held back by its own delay while every other packet keeps its
    // timing, which is how "the descriptor arrived late" is told apart from "the descriptor never came".
    public int delayMs;
}

public sealed class R1PacketFacts
{
    // The revision this build of the fixture decodes.  Kept next to the parser
    // so the fault evidence can state which layout a plan was applied to.
        public static int SupportedProtocol { get { return 64; } }

    public int message = -1;
    public int slot = -1;
    public uint transaction;
    public uint entity;
    public uint epoch;
    public int floor;
    public int payloadOffset;
    public bool wrapped;
    public bool parsed;
    public bool hasIdentity;
    public bool gameplay;
    // Wire revision this datagram belongs to.  The observation adapter is a
    // versioned input (plan 3.2 / 5.2): a 36-byte protocol 18/19 identity
    // envelope and the recorded 12-byte protocol 17 envelope are all decoded,
    // so the frozen red-line evidence keeps its original meaning while new
    // candidates are read with their own layout.  The revision is taken from the
    // inner payload's own version byte, which every builder writes, rather than
    // assumed from the envelope shape alone.
    public int protocol = 17;
    public string error = "";

    // v17 Blank: transaction at 24, not 8 (centre.x). ACK: transaction at 8.
    // Goop is decoded as emitted, including the product's rejected 6B request.
    public static R1PacketFacts Parse(byte[] data)
    {
        R1PacketFacts f = new R1PacketFacts();
        if (!Magic(data, 0)) { f.error = "magic/header"; return f; }
        int o = 0;
        bool envelope36 = false;
        bool envelope12 = false;
        if (data[4] == 15)
        {
            // protocol 18: 36B header, innerPayloadLength at [32], reserved [34].
            // protocol 17: 12B header, inner payload straight at [12].
            // The v18 shape is only taken when every one of its fields agrees,
            // otherwise the recorded v17 layout is used.
            if (data.Length >= 42 && data[5] <= 2
                && BitConverter.ToUInt16(data, 32) == data.Length - 36
                && BitConverter.ToUInt16(data, 34) == 0 && Magic(data, 36))
            { o = 36; envelope36 = true; }
            else if (data.Length >= 18 && Magic(data, 12)) { o = 12; envelope12 = true; }
            else { f.error = "envelope/inner"; return f; }
        }
        f.payloadOffset = o;
        f.wrapped = o != 0;
        f.message = data[o + 4];
        if (f.wrapped)
        {
            f.floor = BitConverter.ToUInt16(data, 6);
            f.epoch = BitConverter.ToUInt32(data, 8);
        }
        int length = data.Length - o;
        // Revision resolution (R6-P05): the datagram's own revision byte is the
        // only ground truth, and where it lives differs by message family (coin
        // and goop at 5; the blank/ACK/shot/mesh family at 7), exactly as the
        // product's own shape checks read it.  The 36B envelope's inner byte 5 is
        // NOT a revision for the latter - it is the slot - so an envelope-level
        // guess would refuse "protocol/80" on every real blank and ACK, leaving a
        // plan's directed rules to be silently skipped for revisions 19..23.  A
        // revision outside the admitted range is refused outright instead of
        // being clamped to 18, so an unknown layout is never decoded.
        int revisionOffset = RevisionOffsetFor(f.message);
        if (revisionOffset >= 0)
        {
            if (length < revisionOffset + 1) { f.error = "revision/length"; return f; }
            int revision = data[o + revisionOffset];
            if (revision < R1FaultPlan.MinSupportedProtocol || revision > R1FaultPlan.MaxSupportedProtocol)
            { f.error = "protocol/" + f.message.ToString("X2"); return f; }
            f.protocol = revision;
        }
        else f.protocol = envelope36 ? 18 : 17;
        // The envelope shape and the inner revision must agree: the 12B header is
        // the recorded protocol-17 layout and the 36B one is 18+.  This keeps the
        // frozen "v18 is not v17" refusal while letting each admitted revision be
        // decoded with its own layout.
        if (f.wrapped && ((envelope36 && f.protocol < 18) || (envelope12 && f.protocol != 17)))
        { f.error = "protocol/" + f.message.ToString("X2"); return f; }
        int identityOffset = -1;
        int minimum = 8;
        int exact = 0;
        switch (f.message)
        {
            case 0x01:
                // The pose carries no revision byte, so its width follows the interior length the
                // envelope already declares, against the table of layouts that actually shipped:
                // 28B is the recorded v17 interior, 32B is v18..23 (source tick), 40B is v24,
                // 44B is v25+ (the weapon footer, widened by the hand offset), 48B is 27+ (the
                // footer's later fields) and 56B is 46+ (the same footer carrying the shooter's two
                // body colours).  A length outside
                // that table is refused instead of being decoded as one of them, so a directed
                // pose rule can never become a silent no-op.
                exact = !envelope36 ? 28
                    : length == 56 ? 56 : length == 52 ? 52 : length == 48 ? 48 : length == 44 ? 44
                    : length == 40 ? 40 : 32;
                identityOffset = 24; f.slot = Byte(data, o + 5);
                break;
            // protocol 29 (R9) widens the blank request to carry the initiator's capabilities;
            // the fields this parser reads (center/radius/txn) keep their offsets.
            case 0x80: exact = f.protocol >= 29 ? 52 : 28; identityOffset = 24; f.slot = Byte(data, o + 5); break;
            // R9.2: the active-item submission and its answer exist only from protocol 30; naming
            // them in a plan for an older revision is refused instead of being read as an unknown
            // type of some minimum length.  Both carry the item id at 8, so the item is the
            // identity a directed rule can select on.
            case 0x5B: case 0x5E:
                if (f.protocol < 30) { f.error = "protocol/" + f.message.ToString("X2"); return f; }
                exact = f.protocol >= 31 ? 28 : 24; identityOffset = 8; break;
            // R9.13/R9.14: the damage-credit message exists only from protocol 40 and is the same 28
            // bytes as the pair above.  Protocol 41 changed what the fields *mean* (a cumulative
            // ledger total plus a generation) without changing the width or the identity offset at 8,
            // so a directed rule still selects the same thing and the parser admits both.
            case 0x5F:
                if (f.protocol < 40) { f.error = "protocol/" + f.message.ToString("X2"); return f; }
                exact = 28; identityOffset = 8; break;
            // R10.3 (plan 13.4): the death descriptor entered at protocol 42 with six bytes per entity
            // (id, angle, cause, category, flags) and the entity count in the same slot the enemy family
            // uses; protocol 44 widened it to seven by adding the corpse policy, and protocol 45 to nine
            // by adding the victim's status and the native death variant.  The width follows the
            // datagram's own revision, so a plan for an older product is still measured against that
            // product's real layout instead of the current one.
            case 0x1A:
                if (f.protocol < 42) { f.error = "protocol/" + f.message.ToString("X2"); return f; }
                // Protocol 54 adds the corpse colour the authority's own corpse path wrote
                // (`tintFlags` + RGBA), taking the record from 9 to 14 bytes.  Revision 65 (W-1) then
                // appended a 4-byte streamSeq to the datagram tail (reliable-stream delivery number);
                // the exact length therefore grows by 4 from 65 on, records unchanged.  The width
                // follows the datagram's own revision, exactly as the 44/45/54 widening does.
                exact = 8 + (f.protocol >= 54 ? 14 : f.protocol >= 45 ? 9 : f.protocol >= 44 ? 7 : 6)
                    * (data.Length > 6 ? data[6] : 0) + (f.protocol >= 65 ? 4 : 0);
                identityOffset = 8; break;
            case 0x84: exact = 16; identityOffset = 8; f.slot = Byte(data, o + 5); break;
            // R8.3 / plan 11.3: the weapon descriptor and its request.  They are recognised so the
            // harness can see them at all; no directed rule is authored against them yet.
            case 0x18: exact = 40; identityOffset = 8; f.slot = Byte(data, o + 5); break;
            case 0x19: exact = 12; identityOffset = 8; f.slot = Byte(data, o + 5); break;
            case 0x85: exact = 40; identityOffset = 8; f.slot = Byte(data, o + 5); break;
            // Coin traffic (R3): protocol 19 reshaped every one of these - the
            // grant carries the cumulative commit, the claim a transaction id,
            // the acknowledgement a durable watermark and the adopt a revision -
            // so the expected length follows the datagram's own revision.
            case 0x40: exact = f.protocol >= 19 ? 38 : 22; identityOffset = 6; break;
            case 0x41: exact = f.protocol >= 19 ? 22 : 18; identityOffset = 6; break;
            case 0x42: exact = f.protocol >= 19 ? 61 : 21; identityOffset = 6; break;
            case 0x43: exact = f.protocol >= 19 ? 15 : 11; identityOffset = 6; break;
            case 0x44: exact = f.protocol >= 19 ? 51 : 10; identityOffset = 6; break;
            case 0x45: exact = f.protocol >= 19 ? 61 : 42; identityOffset = 6; break;
            case 0x46: exact = f.protocol >= 19 ? 34 : 24; identityOffset = 6; break;
            case 0x47: exact = f.protocol >= 19 ? 22 : 14; identityOffset = 6; break;
            case 0x4A: exact = 37; identityOffset = 6; break;
            case 0x4B:
                // Protocol 19 income/live-coin baseline: variable size, so the
                // two counts must reconstruct the payload length exactly.
                minimum = 46;
                if (length >= 46)
                {
                    int terminals = BitConverter.ToUInt16(data, o + 42);
                    int at = o + 44 + terminals * 9;
                    if (at + 2 > data.Length) { f.error = "baseline/terminals"; return f; }
                    int coins = BitConverter.ToUInt16(data, at);
                    exact = 46 + terminals * 9 + coins * 36;
                }
                break;
            case 0x48:
                minimum = 13; identityOffset = 6;
                if (length >= minimum)
                {
                    int keyLength = BitConverter.ToUInt16(data, o + 10);
                    if (keyLength < 1 || keyLength > 48 || length <= 12 + keyLength)
                    { f.error = "goop/key"; return f; }
                    int count = data[o + 12 + keyLength];
                    if (count < 1 || count > 14) { f.error = "goop/count"; return f; }
                    exact = 13 + keyLength + 21 * count;
                }
                break;
            case 0x49: exact = 6; minimum = 6; break;
            case 0x13:
                minimum = 9;
                if (length >= 9)
                {
                    minimum = 9 + data[o + 8];
                    if (data[o + 8] == 0) { f.error = "enemy/guid"; return f; }
                    f.entity = BitConverter.ToUInt16(data, o + 6);
                    f.transaction = f.entity; f.hasIdentity = true;
                }
                break;
            case 0x11:
                if (length >= 8) exact = 8 + 3 * data[o + 6];
                if (length >= 11 && data[o + 6] > 0)
                { f.entity = BitConverter.ToUInt16(data, o + 8); f.transaction = f.entity; f.hasIdentity = true; }
                break;
            case 0x30: case 0x77:
                minimum = 12; identityOffset = 8;
                if (length >= 12)
                {
                    exact = 12 + data[o + 6] * (f.message == 0x30 ? 48 : 52);
                    if (length >= 16 && data[o + 6] > 0) f.entity = BitConverter.ToUInt32(data, o + 12);
                }
                if (f.message == 0x77) { f.slot = Byte(data, o + 5); }
                break;
            case 0x31: case 0x78: case 0x7A:
                if (length >= 8)
                {
                    exact = 8 + data[o + 6] * 4;
                    if (data[o + 6] > 0) identityOffset = 8;
                }
                if (f.message != 0x31) { f.slot = Byte(data, o + 5); }
                break;
            case 0x79:
                minimum = 56; identityOffset = 12; f.slot = Byte(data, o + 5);
                if (length >= 56) { exact = 56 + data[o + 6] * 14; f.entity = BitConverter.ToUInt32(data, o + 8); }
                break;
        }
        if (length < minimum || (exact != 0 && length != exact))
        { f.error = "length/" + f.message.ToString("X2"); return f; }
        if (identityOffset >= 0)
        {
            if (length < identityOffset + 4) { f.error = "identity/length"; return f; }
            f.transaction = BitConverter.ToUInt32(data, o + identityOffset);
            f.hasIdentity = true;
        }
        f.gameplay = f.wrapped || f.message == 1;
        f.parsed = true;
        return f;
    }

    // Where a message family carries its own revision byte, taken from the
    // product's own shape checks (coin 0x40..0x47 and 0x4A/0x4B, and the whole
    // GoopWire family, read it at 5; the blank 0x80, ACK 0x84/0x85, shot
    // 0x77/0x78 and mesh 0x79/0x7A families read it at 7).  -1 means the family
    // carries none, so the fixture falls back to the envelope's own layout.
    private static int RevisionOffsetFor(int message)
    {
        switch (message)
        {
            case 0x40: case 0x41: case 0x42: case 0x43: case 0x44: case 0x45:
            case 0x46: case 0x47: case 0x48: case 0x49: case 0x4A: case 0x4B:
                return 5;
            case 0x77: case 0x78: case 0x79: case 0x7A: case 0x80: case 0x84: case 0x85:
            case 0x5B: case 0x5E: case 0x5F: case 0x1A:
                return 7;
            default: return -1;
        }
    }

    private static int Byte(byte[] data, int offset) { return data.Length > offset ? data[offset] : -1; }
    private static bool Magic(byte[] data, int offset)
    {
        return data != null && data.Length >= offset + 6 && data[offset] == 69 && data[offset + 1] == 84
            && data[offset + 2] == 71 && data[offset + 3] == 77;
    }
    public static string Hash(byte[] bytes)
    {
        using (SHA256 algorithm = SHA256.Create())
            return BitConverter.ToString(algorithm.ComputeHash(bytes)).Replace("-", "");
    }
    public string Identity
    {
        get { return epoch + "/" + floor + "/" + slot + "/" + message + "/" + entity + "/" + transaction; }
    }
}

public sealed class R1FaultScheduler
{
    public sealed class Delivery
    {
        public byte[] packet;
        public string role;
        public string direction;
        public string stage;
        public long input;
        public long streamOrdinal;
        public long scheduleOrdinal;
        public double acceptedMs;
        public double due;
        public string reason;
        public R1PacketFacts facts;
    }
    private sealed class ReorderWindow
    {
        public R1FaultRule rule;
        public readonly List<Delivery> held = new List<Delivery>();
        public readonly HashSet<string> identities = new HashSet<string>(StringComparer.Ordinal);
        public double expires;
        public int completed;
    }
    private readonly R1FaultPlan plan;
    private readonly uint seed;
    private readonly Dictionary<string, long> streamOrdinals = new Dictionary<string, long>();
    private readonly Dictionary<string, int> ruleCounts = new Dictionary<string, int>();
    private readonly Dictionary<string, ReorderWindow> reorder = new Dictionary<string, ReorderWindow>();
    private readonly List<Delivery> pending = new List<Delivery>();
    private long inputOrdinal;
    private long scheduleOrdinal;
    private double armedAt;
    private double manualOutageUntil;
    private bool active;
    public string Stage { get; private set; }
    public int Drops { get; private set; }
    public int Duplicates { get; private set; }
    public int Delayed { get; private set; }
    public int ExplicitWindows { get; private set; }
    public int IncompleteWindows { get; private set; }
    public int Cancelled { get; private set; }
    public int PendingCount
    {
        get
        {
            int count = pending.Count;
            foreach (ReorderWindow window in reorder.Values) count += window.held.Count;
            return count;
        }
    }
    public Action<Delivery, string> Trace;
    public R1FaultScheduler(R1FaultPlan config, int fixedSeed)
    {
        config.Validate(); plan = config; seed = unchecked((uint)fixedSeed); Stage = "setup";
    }
    public void Arm(string stage, bool enabled, double now)
    {
        if (string.IsNullOrEmpty(stage)) throw new ArgumentException("Fault stage is required");
        if (PendingCount != 0) throw new InvalidOperationException("Cannot arm a new case with pending datagrams");
        Stage = stage; active = enabled; armedAt = now; manualOutageUntil = 0;
        ruleCounts.Clear(); reorder.Clear(); streamOrdinals.Clear();
    }
    public void Accept(byte[] packet, string role, string direction, double now)
    {
        if (packet == null || packet.Length > 65507) throw new ArgumentException("UDP payload");
        bool datagram = plan.scope == "datagram";
        // Transport faults do not interpret a possibly newer product wire layout.
        R1PacketFacts facts = datagram
            ? new R1PacketFacts { protocol = 0, error = "not-decoded/datagram-scope" }
            : R1PacketFacts.Parse(packet);
        // Legacy gameplay streams still exclude handshakes/heartbeats.
        string stream = role + "/" + direction + (datagram ? "/datagram" : facts.gameplay ? "/game" : "/control");
        long ordinal;
        streamOrdinals.TryGetValue(stream, out ordinal);
        streamOrdinals[stream] = ++ordinal;
        Delivery item = new Delivery { packet = (byte[])packet.Clone(), role = role, direction = direction,
            input = ++inputOrdinal, streamOrdinal = ordinal, stage = Stage, facts = facts, reason = "clean", acceptedMs = now };
        Emit(item, "received");
        bool gameplay = active && (datagram || (facts.parsed && facts.gameplay));
        if (active && (plan.outageRole == "*" || plan.outageRole == role)
            && ((plan.outageMs > 0 && now - armedAt < plan.outageMs) || now < manualOutageUntil)
            && (gameplay || plan.includeControlInOutage))
        { Drop(item, "outage"); return; }
        uint draw = Draw(seed, role, direction, ordinal);
        bool directedDuplicate = false;
        if (gameplay)
        {
            for (int r = 0; r < plan.rules.Length; r++)
            {
                R1FaultRule rule = plan.rules[r];
                if (rule.message != facts.message || (rule.role != "*" && rule.role != role)
                    || (rule.direction != "*" && rule.direction != direction)) continue;
                string key = stream + "/" + r;
                int count;
                ruleCounts.TryGetValue(key, out count);
                if (rule.action.StartsWith("order", StringComparison.Ordinal))
                {
                    if (!facts.hasIdentity) throw new InvalidOperationException("Cannot reorder a packet without a v17 identity");
                    ReorderWindow window;
                    if (!reorder.TryGetValue(key, out window))
                    {
                        window = new ReorderWindow { rule = rule };
                        reorder.Add(key, window);
                    }
                    if (window.completed >= rule.limit) continue;
                    if (!window.identities.Add(facts.Identity)) { Drop(item, "held-retransmission"); return; }
                    if (window.held.Count == 0) window.expires = now + 2000;
                    window.held.Add(item); Emit(item, "held");
                    int needed = rule.action == "order21" ? 2 : 3;
                    if (window.held.Count == needed)
                    {
                        int[] order = needed == 2 ? new int[] { 1, 0 } : new int[] { 0, 2, 1 };
                        Delivery[] held = window.held.ToArray();
                        window.held.Clear(); window.identities.Clear(); window.completed++; ExplicitWindows++;
                        for (int i = 0; i < needed; i++)
                            Schedule(held[order[i]], now + plan.latencyMs + i * 2, rule.action);
                    }
                    return;
                }
                if (count >= rule.limit) continue;
                ruleCounts[key] = count + 1;
                if (rule.action == "drop") { Drop(item, "directed-first"); return; }
                if (rule.action == "delay")
                {
                    Schedule(item, now + rule.delayMs, "directed-delay");
                    Delayed++;
                    return;
                }
                directedDuplicate = true;
            }
            if ((int)(draw % 100) < plan.lossPercent) { Drop(item, "seeded-loss"); return; }
        }
        int delay = gameplay ? plan.latencyMs + (plan.jitterMs == 0 ? 0
            : (int)((draw >> 8) % (uint)(plan.jitterMs * 2 + 1)) - plan.jitterMs) : 0;
        Schedule(item, now + delay, gameplay ? "profile" : "unaffected");
        if (directedDuplicate || (gameplay && (int)((draw >> 16) % 100) < plan.duplicatePercent))
        {
            Schedule(Copy(item), now + delay + 2, directedDuplicate ? "directed-duplicate" : "seeded-duplicate");
            Duplicates++;
        }
    }
    private static Delivery Copy(Delivery d)
    {
        return new Delivery { packet = d.packet, role = d.role, direction = d.direction, stage = d.stage,
            input = d.input, streamOrdinal = d.streamOrdinal, facts = d.facts, acceptedMs = d.acceptedMs };
    }
    private void Drop(Delivery item, string reason) { Drops++; item.reason = reason; Emit(item, "dropped"); }
    private void Emit(Delivery item, string action) { if (Trace != null) Trace(item, action); }
    private void Schedule(Delivery item, double due, string reason)
    {
        if (PendingCount >= 8192) throw new InvalidOperationException("R1 fault queue cap 8192 exceeded");
        item.due = due; item.reason = reason; item.scheduleOrdinal = ++scheduleOrdinal;
        pending.Add(item); Emit(item, "scheduled");
    }
    public List<Delivery> Drain(double now)
    {
        foreach (ReorderWindow window in reorder.Values)
            if (window.held.Count > 0 && now >= window.expires)
            {
                Delivery[] held = window.held.ToArray();
                window.held.Clear(); window.identities.Clear(); window.completed++; IncompleteWindows++;
                foreach (Delivery item in held) Schedule(item, now, "incomplete-order-window");
            }
        pending.Sort(delegate(Delivery a, Delivery b)
        { int order = a.due.CompareTo(b.due); return order != 0 ? order : a.scheduleOrdinal.CompareTo(b.scheduleOrdinal); });
        List<Delivery> ready = new List<Delivery>();
        int count = 0;
        while (count < pending.Count && pending[count].due <= now) ready.Add(pending[count++]);
        if (count > 0) pending.RemoveRange(0, count);
        return ready;
    }
    // Cancel never flushes old held packets into the next case.
    public void Cancel()
    {
        foreach (Delivery item in pending) { item.reason = "case-reset"; Emit(item, "cancelled"); Cancelled++; }
        pending.Clear();
        foreach (ReorderWindow window in reorder.Values)
        {
            foreach (Delivery item in window.held) { item.reason = "case-reset"; Emit(item, "cancelled"); Cancelled++; }
            if (window.held.Count > 0) IncompleteWindows++;
        }
        reorder.Clear(); active = false;
    }
    public void Outage(int milliseconds, double now)
    {
        if (!active || milliseconds < 1 || milliseconds > 12000)
            throw new InvalidOperationException("Outage requires an armed stage and 1..12000ms");
        manualOutageUntil = now + milliseconds;
    }
    public void Quiesce() { active = false; manualOutageUntil = 0; }
    public static uint Draw(uint seed, string role, string direction, long ordinal)
    {
        uint value = seed ^ unchecked((uint)ordinal * 747796405u) ^ (uint)(ordinal >> 32);
        foreach (char c in role + direction) value = unchecked((value ^ c) * 16777619u);
        value ^= value << 13; value ^= value >> 17; value ^= value << 5;
        return value;
    }
}
