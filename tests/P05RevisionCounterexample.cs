using System;
using System.Collections.Generic;

// R6-P05 counterexample runner: the same program is compiled twice, once
// against the archived fault engine (the pre-R6-P05 fixture) and once against
// the current one.  It builds only the datagram shapes the product writes and
// asks the engine to (a) admit them and (b) apply a directed rule - no Unity, no
// product writes, no sockets.  A refused parse turns the rule into a silent
// no-op, which is exactly the counterexample the widened revision range closes.
public static class P05RevisionCounterexample
{
    public static int Main(string[] args)
    {
        string label = args.Length > 0 ? args[0] : "engine";
        int revision = args.Length > 1 ? int.Parse(args[1]) : 23;
        List<string> lines = new List<string>();
        int refusals = 0;
        lines.Add("planCeiling\t" + R1FaultPlan.MaxSupportedProtocol);
        lines.Add("parserRevision\t" + R1PacketFacts.SupportedProtocol);
        foreach (int type in new int[] { 0x01, 0x80, 0x84, 0x85, 0x49, 0x7A })
        {
            R1PacketFacts f = R1PacketFacts.Parse(Packet(type, 4321, revision));
            lines.Add("parse\t" + type.ToString("X2") + "\tparsed=" + f.parsed + "\tprotocol=" + f.protocol
                + "\terror=" + f.error);
            if (!f.parsed) refusals++;
        }
        int drops = -1;
        int delivered = -1;
        string planError = "";
        try
        {
            R1FaultPlan plan = new R1FaultPlan
            {
                id = "p05-counterexample", protocol = revision,
                rules = new R1FaultRule[] { new R1FaultRule {
                    message = 0x80, action = "drop", direction = "c2h", role = "C" } }
            };
            R1FaultScheduler scheduler = new R1FaultScheduler(plan, 438270);
            scheduler.Arm("p05", true, 0);
            scheduler.Accept(Packet(0x80, 1, revision), "C", "c2h", 0);
            drops = scheduler.Drops;
            delivered = scheduler.Drain(50).Count;
        }
        catch (Exception e) { planError = e.GetType().Name + ": " + e.Message; }
        if (planError.Length != 0) lines.Add("directedPlan\trefused\t" + planError);
        else lines.Add("directedPlan\tadmitted\tdrops=" + drops + "\tdelivered=" + delivered);
        if (drops != 1) refusals++;
        lines.Add("VERDICT\t" + (refusals == 0 ? "ADMITTED" : "REFUSED") + "\trefusals=" + refusals);
        Console.WriteLine("RUN " + label + " revision=" + revision);
        foreach (string line in lines) Console.WriteLine(line);
        return refusals == 0 ? 0 : 1;
    }

    // The 36B identity envelope the product has written since protocol 18, with
    // the revision byte where each message family keeps it (blank/ACK/shot/mesh
    // at 7, coin and goop at 5, pose none at all).
    private static byte[] Packet(int type, uint identity, int revision)
    {
        // protocol 18 widened the pose to 32B (24 + the source tick at [28]);
        // the blank family has been 28B since the recorded layout.
        int size = type == 1 ? 32 : type == 0x80 ? 28 : type == 0x84 ? 16 : type == 0x85 ? 40
            : type == 0x49 ? 6 : type == 0x7A ? 12 : 24;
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
}
