using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;

// Runs out of process, only after the runner has already rejected the game.
internal static class ProbeFailureDump
{
    [DataContract]
    private sealed class Launch
    {
        [DataMember(Name = "pid")] public int Pid;
        [DataMember(Name = "start")] public string Start;
        [DataMember(Name = "executable")] public string Executable;
    }

    [DllImport("dbghelp.dll", SetLastError = true)]
    private static extern bool MiniDumpWriteDump(IntPtr process, uint processId, IntPtr file,
        uint type, IntPtr exception, IntPtr userStream, IntPtr callback);

    public static int Main(string[] args)
    {
        try
        {
            if (args.Length != 1) throw new ArgumentException("Expected owned runtime directory");
            string runtime = Path.GetFullPath(args[0]);
            string ownerRoot = File.ReadAllText(Path.Combine(runtime, "generation-probe-owned.txt")).Trim();
            if (!String.Equals(Path.GetFullPath(ownerRoot), Directory.GetParent(runtime).FullName,
                StringComparison.OrdinalIgnoreCase)) throw new InvalidOperationException("Runtime ownership mismatch");
            Launch launch;
            using (FileStream source = File.OpenRead(Path.Combine(runtime, "launch.json")))
                launch = (Launch)new DataContractJsonSerializer(typeof(Launch)).ReadObject(source);
            using (Process process = Process.GetProcessById(launch.Pid))
            {
                DateTime start = DateTime.Parse(launch.Start, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind);
                if (process.HasExited || process.StartTime.ToUniversalTime().Ticks != start.ToUniversalTime().Ticks
                    || !String.Equals(Path.GetFullPath(process.MainModule.FileName), Path.GetFullPath(launch.Executable),
                        StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("Process ownership mismatch");
                using (StreamWriter threads = new StreamWriter(new FileStream(Path.Combine(runtime, "stall-threads.tsv"),
                    FileMode.CreateNew, FileAccess.Write)))
                {
                    threads.WriteLine("utc\tcpuMs\tworkingSetBytes");
                    threads.WriteLine(DateTime.UtcNow.ToString("o") + "\t"
                        + process.TotalProcessorTime.TotalMilliseconds.ToString("R", CultureInfo.InvariantCulture)
                        + "\t" + process.WorkingSet64);
                    threads.WriteLine("threadId\tstate\twaitReason\tcpuMs");
                    foreach (ProcessThread thread in process.Threads)
                    {
                        try
                        {
                            System.Diagnostics.ThreadState state = thread.ThreadState;
                            threads.WriteLine(thread.Id + "\t" + state + "\t"
                                + (state == System.Diagnostics.ThreadState.Wait ? thread.WaitReason.ToString() : "-")
                                + "\t" + thread.TotalProcessorTime.TotalMilliseconds.ToString("R", CultureInfo.InvariantCulture));
                        }
                        catch (Win32Exception) { threads.WriteLine(thread.Id + "\tunavailable\t-\t-"); }
                        finally { thread.Dispose(); }
                    }
                }
                using (FileStream dump = new FileStream(Path.Combine(runtime, "stall.dmp"), FileMode.CreateNew,
                    FileAccess.ReadWrite, FileShare.None))
                    if (!MiniDumpWriteDump(process.Handle, (uint)process.Id, dump.SafeFileHandle.DangerousGetHandle(),
                        0x1000, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero))
                        throw new Win32Exception(Marshal.GetLastWin32Error());
            }
            Console.WriteLine("OWNED_STALL_DUMP_COMPLETE");
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex.GetType().Name + ": " + ex.Message);
            return 1;
        }
    }
}
