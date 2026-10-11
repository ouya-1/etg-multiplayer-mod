// No Steam or Unity. Executes the actual supervisor job-binding method in a disposable process.
using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Threading;
using EtgMultiplayer.SteamPair;
internal static class NasJobLifetimeTests
{
    public static int Main(string[] args)
    {
        if (args.Length == 1 && args[0] == "child") { Thread.Sleep(60000); return 0; }
        typeof(NasSpoolAgent).GetMethod("OwnProcessTree", BindingFlags.NonPublic | BindingFlags.Static).Invoke(null, null);
        Process child = Process.Start(new ProcessStartInfo(Assembly.GetExecutingAssembly().Location, "child") { UseShellExecute = false, CreateNoWindow = true });
        Console.WriteLine(child.Id); Console.Out.Flush();
        Thread.Sleep(60000); return 0;
    }
}
