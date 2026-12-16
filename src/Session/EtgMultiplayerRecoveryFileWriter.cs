using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;

namespace EtgMultiplayer
{
    internal sealed class RecoveryFileWriter
    {
        internal sealed class Write
        {
            internal string Path;
            internal byte Kind;
            internal byte[] Payload;
            internal bool Completed;
            internal Exception Error;
        }

        private readonly object gate = new object();
        private readonly Queue<Write> pending = new Queue<Write>();
        private readonly Action<string, byte, byte[]> writeFile;
        private Thread worker;
        private bool stopping;

        internal RecoveryFileWriter(Action<string, byte, byte[]> writeFile)
        {
            this.writeFile = writeFile;
        }

        internal Write Enqueue(string path, byte kind, byte[] payload)
        {
            var write = new Write { Path = path, Kind = kind, Payload = payload };
            lock (gate)
            {
                pending.Enqueue(write);
                if (worker == null)
                {
                    stopping = false;
                    worker = new Thread(Run) { IsBackground = true, Name = "ETGM recovery writer" };
                    worker.Start();
                }
                Monitor.PulseAll(gate);
            }
            return write;
        }

        internal bool IsCompleted(Write write)
        {
            lock (gate) return write.Completed;
        }

        internal void Wait(Write write)
        {
            lock (gate)
                while (!write.Completed) Monitor.Wait(gate);
        }

        internal void RequireSuccess(Write write)
        {
            Wait(write);
            if (write.Error != null) throw new IOException("Recovery write failed: " + write.Path, write.Error);
        }

        internal void Stop()
        {
            Thread running;
            lock (gate)
            {
                running = worker;
                stopping = true;
                Monitor.PulseAll(gate);
            }
            if (running != null) running.Join();
        }

        private void Run()
        {
            while (true)
            {
                Write write;
                lock (gate)
                {
                    while (pending.Count == 0 && !stopping) Monitor.Wait(gate);
                    if (pending.Count == 0)
                    {
                        worker = null;
                        return;
                    }
                    write = pending.Dequeue();
                }
                Exception error = null;
                try { writeFile(write.Path, write.Kind, write.Payload); }
                catch (Exception failure) { error = failure; }
                lock (gate)
                {
                    write.Payload = null;
                    write.Error = error;
                    write.Completed = true;
                    Monitor.PulseAll(gate);
                }
            }
        }
    }
}
