using System;
using System.Collections.Generic;
using System.IO;

// The runner owns real sockets and delivery order. This adapter only reads
// the frozen plan and labels case observations; it never claims a delivery.
public static class FaultScript
{
    public static R1FaultPlan Plan = new R1FaultPlan();
    public static int Seed;
    public static string[] Rules = new string[0];
    public static bool Active { get { return Plan.id != "clean"; } }
    public static void Configure(string path, int seed, string logPath)
    {
        Seed = seed;
        Plan = string.IsNullOrEmpty(path) ? new R1FaultPlan()
            : TestDungeonAssets.ReadJson<R1FaultPlan>(File.ReadAllText(path));
        Plan.Validate();
        Rules = new[] { Plan.id };
        if (File.Exists(logPath)) throw new IOException("Fault input evidence already exists");
        // The plan's authored revision and the revision this run is testing are
        // both recorded: a rule authored for protocol 17 that is applied to a
        // protocol 19 layout must be visible in the evidence, not implied.
        File.WriteAllText(logPath, "source\tprofile\tplanProtocol\ttestedProtocol\tseed\tactualDeliveries\nrunner\t"
            + Plan.id + "\t" + Plan.protocol + "\t" + R1PacketFacts.SupportedProtocol
            + "\t" + Seed + "\tsee faults/*-delivery.tsv\n");
    }
}
public static class FourPlayerScenarioBridge { public static string Role; }
