// Entry point for the offline exit-gate contract executable.  Kept separate so the
// generated probe (extracted product source) can be compiled next to the harness.
public static class ExitGateContractMain
{
    public static int Main(string[] args)
    {
        int failures = ExitGateContractTests.Run(args.Length > 0 ? args[0] : ".");
        System.Console.WriteLine(ExitGateContractTests.Report());
        System.Console.WriteLine("EXIT_GATE_CONTRACT_FAILURES " + failures);
        return failures;
    }
}
