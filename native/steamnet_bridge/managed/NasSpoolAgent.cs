// Test-only NAS IPC adapter. No Unity, Steam login, or direct game-to-game route.
// SSH provides LAN confidentiality; an ephemeral capability binds the VM to one run.
using System;
using System.Diagnostics;
using System.IO;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

namespace EtgMultiplayer.SteamPair
{
    internal sealed class NasSpoolOptions
    {
        public string runId, token, directory, relay, relayHash, relayConfig;
        public int port, timeout;
    }
    internal static class NasSpoolAgent
    {
        private const long MaxFile = 256L * 1024 * 1024;
        private const int Chunk = 65536;
        // Bind the supervisor itself before creating a child. Descendants inherit this job.
        // The non-inheritable handle intentionally lives until process exit: the OS closes it
        // then and terminates any surviving child even if an old worker kills only this PID.
        private static IntPtr lifetimeJob;
        [StructLayout(LayoutKind.Sequential)] private struct BasicLimits
        {
            public long processTime, jobTime; public uint flags;
            public UIntPtr minWorkingSet, maxWorkingSet; public uint activeProcesses;
            public UIntPtr affinity; public uint priority, scheduling;
        }
        [StructLayout(LayoutKind.Sequential)] private struct IoCounters
        { public ulong readOps, writeOps, otherOps, readBytes, writeBytes, otherBytes; }
        [StructLayout(LayoutKind.Sequential)] private struct ExtendedLimits
        {
            public BasicLimits basic; public IoCounters io;
            public UIntPtr processMemory, jobMemory, peakProcessMemory, peakJobMemory;
        }
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr CreateJobObject(IntPtr attributes, string name);
        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool SetInformationJobObject(IntPtr job, int kind, ref ExtendedLimits value, uint size);
        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool AssignProcessToJobObject(IntPtr job, IntPtr process);
        private static void OwnProcessTree()
        {
            lifetimeJob = CreateJobObject(IntPtr.Zero, null);
            Require(lifetimeJob != IntPtr.Zero, "NAS lifetime job creation failed");
            ExtendedLimits limits = new ExtendedLimits(); limits.basic.flags = 0x2000; // KILL_ON_JOB_CLOSE
            Require(SetInformationJobObject(lifetimeJob, 9, ref limits, (uint)Marshal.SizeOf(typeof(ExtendedLimits))), "NAS lifetime job limits failed");
            Require(AssignProcessToJobObject(lifetimeJob, Process.GetCurrentProcess().Handle), "NAS supervisor job assignment failed");
        }
        private static void Require(bool yes, string reason) { if (!yes) throw new InvalidDataException(reason); }
        private static string Hex(byte[] value) { return BitConverter.ToString(value).Replace("-", "").ToLowerInvariant(); }
        private static string Hash(string path)
        {
            using (var s = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            using (var h = SHA256.Create()) return Hex(h.ComputeHash(s));
        }
        private static void Send(BinaryWriter writer, byte type, byte[] payload)
        { Require(payload.Length <= Chunk + 8, "NAS frame cap"); writer.Write(type); writer.Write(payload.Length); writer.Write(payload); writer.Flush(); }
        private static byte[] Read(BinaryReader reader, out byte type)
        {
            type = reader.ReadByte(); int count = reader.ReadInt32();
            Require(count >= 0 && count <= Chunk + 8, "NAS frame cap");
            byte[] b = reader.ReadBytes(count); Require(b.Length == count, "NAS early EOF"); return b;
        }
        private static void Controls(string root, byte flags)
        {
            Require((flags & ~3) == 0, "NAS invalid controls");
            string pause = Path.Combine(root, "pause");
            if ((flags & 1) != 0) { if (!File.Exists(pause)) File.WriteAllText(pause, "NAS pause"); }
            else if (File.Exists(pause)) File.Delete(pause);
            if ((flags & 2) != 0 && !File.Exists(Path.Combine(root, "stop"))) File.WriteAllText(Path.Combine(root, "stop"), "NAS stop");
        }
        public static int Main(string[] args)
        {
            Process child = null;
            try
            {
                Require(args.Length == 1, "NAS config required");
                var json = new JavaScriptSerializer();
                var o = json.Deserialize<NasSpoolOptions>(File.ReadAllText(args[0]));
                Guid.Parse(o.runId);
                Require(o.token != null && System.Text.RegularExpressions.Regex.IsMatch(o.token, "\\A[0-9a-f]{64}\\z"), "NAS invalid capability");
                Require(o.port > 0 && o.port <= 65535 && o.timeout >= 30 && o.timeout <= 1800, "NAS invalid limits");
                string root = Path.GetFullPath(o.directory);
                Require(root.StartsWith(@"C:\EtgmAgent\tools\", StringComparison.OrdinalIgnoreCase) && Directory.Exists(root), "NAS IPC root outside lab");
                Require(!File.Exists(Path.Combine(root, "input.frames")) && !File.Exists(Path.Combine(root, "output.frames")), "NAS refusing existing spool");
                string relay = Path.GetFullPath(o.relay);
                Require(relay.StartsWith(@"C:\EtgmAgent\tools\", StringComparison.OrdinalIgnoreCase) && Hash(relay) == o.relayHash, "NAS relay identity mismatch");
                Require(!o.relayConfig.Contains("\"") && File.Exists(o.relayConfig), "NAS invalid relay config");
                OwnProcessTree();
                var clock = Stopwatch.StartNew();
                using (var tcp = new TcpClient())
                {
                    Require(tcp.ConnectAsync("10.0.2.2", o.port).Wait(10000), "NAS connect timeout");
                    tcp.NoDelay = true;
                    using (NetworkStream net = tcp.GetStream())
                    using (var reader = new BinaryReader(net))
                    using (var writer = new BinaryWriter(net))
                    {
                        net.ReadTimeout = 10000; net.WriteTimeout = 10000;
                        Send(writer, 0, Encoding.ASCII.GetBytes("ETGM-NAS/1\n" + o.runId + "\n" + o.token));
                        byte type; byte[] ack = Read(reader, out type);
                        Require(type == 0 && Encoding.ASCII.GetString(ack) == "OK", "NAS admission rejected");
                        using (var input = new FileStream(Path.Combine(root, "input.frames"), FileMode.CreateNew, FileAccess.Write, FileShare.ReadWrite))
                        {
                            child = Process.Start(new ProcessStartInfo(relay, "\"" + o.relayConfig + "\"") {
                                WorkingDirectory = Path.GetDirectoryName(relay), UseShellExecute = false, CreateNoWindow = true });
                            FileStream output = null; long sent = 0; int oldFlags = -1; bool stopping = false;
                            double nextStatus = 0;
                            try
                            {
                                while (true)
                                {
                                    Require(clock.Elapsed.TotalSeconds < o.timeout, "NAS adapter watchdog expired");
                                    // Connected detects FIN only via Read; Poll covers orderly close with no buffered data.
                                    Require(!(tcp.Client.Poll(0, SelectMode.SelectRead) && tcp.Available == 0), "NAS tunnel disconnected");
                                    for (int i = 0; i < 16 && net.DataAvailable; i++)
                                    {
                                        byte[] b = Read(reader, out type);
                                        if (type == 1)
                                        {
                                            Require(!stopping && b.Length > 8 && BitConverter.ToInt64(b, 0) == input.Position
                                                && input.Position + b.Length - 8 <= MaxFile, "NAS input offset/cap/lifecycle");
                                            input.Write(b, 8, b.Length - 8); input.Flush();
                                        }
                                        else if (type == 2)
                                        {
                                            Require(b.Length == 1 && (!stopping || (b[0] & 2) != 0), "NAS invalid control lifecycle");
                                            Controls(root, b[0]); stopping = (b[0] & 2) != 0;
                                        }
                                        else throw new InvalidDataException("NAS unexpected host message");
                                    }
                                    if (output == null && File.Exists(Path.Combine(root, "output.frames")))
                                        output = new FileStream(Path.Combine(root, "output.frames"), FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                                    bool exited = child.HasExited;
                                    if (output != null)
                                    {
                                        Require(output.Length <= MaxFile && output.Length >= sent, "NAS output cap/truncation");
                                        for (int i = 0; i < 16 && output.Position < output.Length; i++)
                                        {
                                            int count = (int)Math.Min(Chunk, output.Length - output.Position);
                                            byte[] b = new byte[count + 8]; Buffer.BlockCopy(BitConverter.GetBytes(sent), 0, b, 0, 8);
                                            int got = output.Read(b, 8, count); Require(got == count, "NAS output short read");
                                            Send(writer, 3, b); sent += count;
                                        }
                                    }
                                    if (clock.Elapsed.TotalSeconds >= nextStatus)
                                    {
                                        // QGA guest-file-open holds no delete-share and would break relay's
                                        // atomic status rename. Read briefly with delete-share in this process.
                                        try
                                        {
                                            using (var statusFile = new FileStream(Path.Combine(root, "status.json"), FileMode.Open, FileAccess.Read,
                                                FileShare.ReadWrite | FileShare.Delete))
                                            {
                                                Require(statusFile.Length <= 8192, "NAS status cap");
                                                using (var statusReader = new StreamReader(statusFile, Encoding.UTF8))
                                                    Send(writer, 7, Encoding.UTF8.GetBytes(statusReader.ReadToEnd()));
                                            }
                                        }
                                        catch (FileNotFoundException) { } // Snapshot delete/move gap; retry next tick.
                                        nextStatus = clock.Elapsed.TotalSeconds + 0.2;
                                    }
                                    int flags = (File.Exists(Path.Combine(root, "ready")) ? 1 : 0) | (File.Exists(Path.Combine(root, "paused")) ? 2 : 0);
                                    if (flags != oldFlags) { Send(writer, 4, new byte[] { (byte)flags }); oldFlags = flags; }
                                    if (exited && (output == null || output.Position == output.Length))
                                    {
                                        Require(stopping && child.ExitCode == 0 && File.Exists(Path.Combine(root, "result.json")), "NAS relay failed or exited before stop; exit=" + child.ExitCode);
                                        input.Flush();
                                        var summary = new { exitCode = child.ExitCode, inputBytes = input.Position, outputBytes = sent,
                                            inputSha256 = Hash(Path.Combine(root, "input.frames")), outputSha256 = Hash(Path.Combine(root, "output.frames")) };
                                        Send(writer, 5, Encoding.UTF8.GetBytes(json.Serialize(summary)));
                                        ack = Read(reader, out type); Require(type == 6 && ack.Length == 1 && ack[0] == 1, "NAS final receipt missing");
                                        File.WriteAllText(Path.Combine(root, "nas-result.json"), json.Serialize(summary));
                                        Console.WriteLine("NAS_SPOOL PASS"); return 0;
                                    }
                                    Thread.Sleep(2);
                                }
                            }
                            finally { if (output != null) output.Dispose(); }
                        }
                    }
                }
            }
            catch (Exception e) { Console.Error.WriteLine("NAS_SPOOL FAIL " + e.GetType().Name + ": " + e.Message); return 1; }
            finally
            {
                if (child != null)
                {
                    try
                    {
                        if (!child.HasExited)
                        {
                            child.Kill();
                            Require(child.WaitForExit(10000), "NAS child exit unconfirmed; lifetime job will reclaim it");
                        }
                    }
                    finally { child.Dispose(); }
                }
            }
        }
    }
}
