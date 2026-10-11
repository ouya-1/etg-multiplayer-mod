// Entry point for the R2 offline contract executable.  Kept separate from the
// case file so the same sources can be compiled into the shared fixture set.
public static class R2ContractMain
{
    public static int Main(string[] args)
    {
        int failures = R2ContractTests.Run(args.Length > 0 ? args[0] : ".");
        System.Console.WriteLine("R2_CONTRACT_FAILURES " + failures);
        return failures;
    }
}
