// Entry point for the R4 offline contract executable.
public static class R4ContractMain
{
    public static int Main(string[] args)
    {
        int failures = R4GoopContractTests.Run(args.Length > 0 ? args[0] : ".");
        System.Console.WriteLine("R4_CONTRACT_FAILURES " + failures);
        return failures;
    }
}
