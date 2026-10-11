// Entry point for the UI offline contract executable.  Kept separate from the case
// file so the same product source (SteamLobby.cs) is compiled into both the offline
// suite and the game build.
public static class UiContractMain
{
    public static int Main(string[] args)
    {
        int failures = UiContractTests.Run(args.Length > 0 ? args[0] : ".");
        System.Console.WriteLine(UiContractTests.Report());
        System.Console.WriteLine("UI_CONTRACT_FAILURES " + failures);
        return failures;
    }
}
