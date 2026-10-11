// Entry point for the R3 offline contract executable.
public static class R3ContractMain
{
    public static int Main(string[] args)
    {
        int failures = R3ContractTests.Run(args.Length > 0 ? args[0] : ".");
        System.Console.WriteLine("R3_CONTRACT_FAILURES " + failures);
        return failures;
    }
}
