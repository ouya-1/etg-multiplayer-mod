// Entry point for the R13 offline contract executable.  Kept separate from the case
// file so the same state machine source is compiled into both the offline suite and
// the product build.
public static class R13ContractMain
{
    public static int Main(string[] args)
    {
        int failures = R13ContractTests.Run(args.Length > 0 ? args[0] : ".");
        System.Console.WriteLine(R13ContractTests.Report());
        System.Console.WriteLine("R13_CONTRACT_FAILURES " + failures);
        return failures;
    }
}
