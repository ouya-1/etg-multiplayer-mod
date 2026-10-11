// Entry point for the R12 offline contract executable.  Kept separate from the
// case file so the same sources can be compiled into the shared fixture set.
public static class R12ContractMain
{
    public static int Main(string[] args)
    {
        int failures = R12ContractTests.Run(args.Length > 0 ? args[0] : ".");
        System.Console.WriteLine(R12ContractTests.Report());
        System.Console.WriteLine("R12_CONTRACT_FAILURES " + failures);
        return failures;
    }
}
