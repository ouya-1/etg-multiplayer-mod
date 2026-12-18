using System;
internal static class AliveSetFrameworkMain
{
    public static int Main(string[] args)
    {
        if (args.Length != 1 || typeof(object).Assembly.GetName().Name != "mscorlib" ||
            Environment.Version.Major != 4) return 2;
        return AliveSetContractCases.Run(args[0]) == 0 ? 0 : 1;
    }
}